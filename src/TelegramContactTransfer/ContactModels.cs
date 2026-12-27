using System.Text.Json;

namespace TelegramContactTransfer;

public sealed record ContactRecord(
    string Phone,
    string FirstName,
    string LastName,
    long? SourceUserId = null,
    string? Username = null);

public sealed record TransferPlan(
    IReadOnlyList<ContactRecord> SourceContacts,
    IReadOnlyList<ContactRecord> ToImport,
    IReadOnlyList<ContactRecord> SkippedDuplicates);

public static class ContactPlanner
{
    public static string NormalizePhone(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        // Keep only digits so "+98 912-345-6789" and "989123456789" match reliably.
        return new string(raw.Where(char.IsDigit).ToArray());
    }

    public static TransferPlan BuildPlan(
        IEnumerable<ContactRecord> source,
        IEnumerable<ContactRecord> existingDestination)
    {
        var destPhones = existingDestination
            .Select(c => NormalizePhone(c.Phone))
            .Where(p => p.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

        var seenSource = new HashSet<string>(StringComparer.Ordinal);
        var normalizedSource = new List<ContactRecord>();
        var toImport = new List<ContactRecord>();
        var skipped = new List<ContactRecord>();

        foreach (var item in source)
        {
            var phone = NormalizePhone(item.Phone);
            if (phone.Length == 0 || !seenSource.Add(phone))
            {
                continue;
            }

            var cleaned = item with
            {
                Phone = phone,
                FirstName = item.FirstName?.Trim() ?? string.Empty,
                LastName = item.LastName?.Trim() ?? string.Empty,
            };
            normalizedSource.Add(cleaned);

            if (destPhones.Contains(phone))
            {
                skipped.Add(cleaned);
            }
            else
            {
                toImport.Add(cleaned);
            }
        }

        return new TransferPlan(normalizedSource, toImport, skipped);
    }

    public static IReadOnlyList<IReadOnlyList<ContactRecord>> Chunk(
        IReadOnlyList<ContactRecord> items,
        int batchSize = 50)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize), "Batch size must be positive.");
        }

        var result = new List<IReadOnlyList<ContactRecord>>();
        for (var i = 0; i < items.Count; i += batchSize)
        {
            var count = Math.Min(batchSize, items.Count - i);
            result.Add(items.Skip(i).Take(count).ToList());
        }
        return result;
    }

    public static string SerializeBackup(IEnumerable<ContactRecord> contacts)
    {
        var opts = new JsonSerializerOptions { WriteIndented = true };
        return JsonSerializer.Serialize(contacts, opts);
    }
}
