using Spectre.Console;
using TelegramContactTransfer;
using TL;
using WTelegram;

var argsSet = args.ToHashSet(StringComparer.OrdinalIgnoreCase);
var dryRun = argsSet.Contains("--dry-run");
var batchSize = GetIntArg(args, "--batch-size", 50);
var delayMs = GetIntArg(args, "--delay-ms", 1500);
var backupPath = GetStringArg(args, "--backup") ?? Path.Combine("backups", $"source-contacts-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");

AnsiConsole.MarkupLine("[bold cyan]Telegram Contact Transfer v2.0.0 (.NET 8 + WTelegramClient)[/]");

Directory.CreateDirectory("runtime");
var srcCreds = ReadCredentials("SOURCE", "SRC_API_ID", "SRC_API_HASH", Path.Combine("runtime", "source.session"));
var dstCreds = ReadCredentials("DESTINATION", "DST_API_ID", "DST_API_HASH", Path.Combine("runtime", "destination.session"));

using var sourceClient = CreateClient("SOURCE", srcCreds);
await sourceClient.LoginUserIfNeeded();
var sourceContacts = await FetchContactsAsync(sourceClient);

AnsiConsole.MarkupLine($"[green]Loaded[/] {sourceContacts.Count} contact(s) with phone numbers from SOURCE.");

Directory.CreateDirectory(Path.GetDirectoryName(backupPath) ?? ".");
await File.WriteAllTextAsync(backupPath, ContactPlanner.SerializeBackup(sourceContacts));
AnsiConsole.MarkupLine($"[grey]Backup written to:[/] {Markup.Escape(backupPath)}");

using var destClient = CreateClient("DESTINATION", dstCreds);
await destClient.LoginUserIfNeeded();
var destContacts = await FetchContactsAsync(destClient);

var plan = ContactPlanner.BuildPlan(sourceContacts, destContacts);

var summary = new Table().RoundedBorder();
summary.AddColumn("Metric");
summary.AddColumn("Count");
summary.AddRow("Unique source contacts", plan.SourceContacts.Count.ToString());
summary.AddRow("Already on destination (skipped)", plan.SkippedDuplicates.Count.ToString());
summary.AddRow("To import", $"[bold green]{plan.ToImport.Count}[/]");
AnsiConsole.Write(summary);

if (plan.ToImport.Count == 0)
{
    AnsiConsole.MarkupLine("[yellow]Everything is already synced. Nothing to import.[/]");
    return;
}

if (dryRun)
{
    AnsiConsole.MarkupLine("[yellow]Dry-run mode enabled: no contacts were imported.[/]");
    return;
}

if (!argsSet.Contains("--yes") && !AnsiConsole.Confirm($"Import [bold]{plan.ToImport.Count}[/] contact(s) into DESTINATION?"))
{
    AnsiConsole.MarkupLine("[yellow]Cancelled.[/]");
    return;
}

var batches = ContactPlanner.Chunk(plan.ToImport, batchSize);
var importedTotal = 0;

await AnsiConsole.Progress()
    .StartAsync(async ctx =>
    {
        var task = ctx.AddTask("Importing contacts", maxValue: batches.Count);
        var clientId = 1L;

        foreach (var batch in batches)
        {
            var inputs = batch.Select(c => new InputPhoneContact
            {
                client_id = clientId++,
                phone = c.Phone,
                first_name = c.FirstName,
                last_name = c.LastName,
            }).ToArray();

            var res = await InvokeWithFloodRetryAsync(() => destClient.Contacts_ImportContacts(inputs));
            importedTotal += res.imported.Length;
            task.Increment(1);

            if (delayMs > 0)
            {
                await Task.Delay(delayMs);
            }
        }
    });

AnsiConsole.MarkupLine($"[bold green]Transfer complete![/] Imported {importedTotal} of {plan.ToImport.Count} new contact(s).");

static Client CreateClient(string label, (int ApiId, string ApiHash, string SessionPath) creds)
{
    return new Client(what => what switch
    {
        "api_id" => creds.ApiId.ToString(),
        "api_hash" => creds.ApiHash,
        "session_pathname" => creds.SessionPath,
        "phone_number" => AnsiConsole.Ask<string>($"[{label}] Phone number (e.g. +98912...):"),
        "verification_code" => AnsiConsole.Ask<string>($"[{label}] Telegram login code:"),
        "password" => AnsiConsole.Prompt(new TextPrompt<string>($"[{label}] 2FA password:").Secret()),
        _ => null,
    });
}

static (int ApiId, string ApiHash, string SessionPath) ReadCredentials(
    string label,
    string idEnv,
    string hashEnv,
    string sessionPath)
{
    var idRaw = Environment.GetEnvironmentVariable(idEnv);
    var apiId = int.TryParse(idRaw, out var parsed) && parsed > 0
        ? parsed
        : AnsiConsole.Ask<int>($"[{label}] API ID:");

    var apiHash = Environment.GetEnvironmentVariable(hashEnv);
    if (string.IsNullOrWhiteSpace(apiHash))
    {
        apiHash = AnsiConsole.Prompt(new TextPrompt<string>($"[{label}] API Hash:").Secret());
    }

    return (apiId, apiHash.Trim(), sessionPath);
}

static async Task<List<ContactRecord>> FetchContactsAsync(Client client)
{
    var contacts = await client.Contacts_GetContacts();
    return contacts.users.Values
        .OfType<User>()
        .Where(u => !string.IsNullOrWhiteSpace(u.phone))
        .Select(u => new ContactRecord(
            u.phone,
            u.first_name ?? string.Empty,
            u.last_name ?? string.Empty,
            u.id,
            u.username))
        .ToList();
}

static async Task<T> InvokeWithFloodRetryAsync<T>(Func<Task<T>> action, int maxRetries = 4)
{
    for (var attempt = 1; attempt <= maxRetries; attempt++)
    {
        try
        {
            return await action();
        }
        catch (RpcException ex) when (ex.Code == 420 && attempt < maxRetries)
        {
            var waitSeconds = Math.Max(1, ex.X) + 1;
            AnsiConsole.MarkupLine($"[yellow]FloodWait ({attempt}/{maxRetries}): waiting {waitSeconds}s...[/]");
            await Task.Delay(TimeSpan.FromSeconds(waitSeconds));
        }
    }
    throw new InvalidOperationException("Exhausted FloodWait retries.");
}

static string? GetStringArg(string[] argv, string name)
{
    var idx = Array.FindIndex(argv, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
    return idx >= 0 && idx + 1 < argv.Length ? argv[idx + 1] : null;
}

static int GetIntArg(string[] argv, string name, int fallback)
{
    var raw = GetStringArg(argv, name);
    return int.TryParse(raw, out var value) && value > 0 ? value : fallback;
}
