# Telegram-Contact-Transfer v2 (C# / .NET 8)

A fast, safe **C# (.NET 8)** CLI built on **`WTelegramClient`** and **`Spectre.Console`** for syncing Telegram contacts from a source account to a destination account — with deduplication, JSON backups, diff preview, `--dry-run`, and `FloodWait` retry handling.

> The original Python script is preserved in [`legacy/contact_transfer.py`](legacy/contact_transfer.py).

## What Changed in v2

- Complete rewrite on **.NET 8 + `WTelegramClient`** (single clean solution with xUnit tests).
- **Automatic JSON backup** of source contacts before any write operation.
- **Phone normalization & deduplication** against existing destination contacts so already-synced contacts are skipped.
- **`--dry-run` preview mode** with a `Spectre.Console` diff summary table.
- **Batched imports** (`--batch-size`, `--delay-ms`) with `420 FLOOD_WAIT` retries.
- **Secret prompts** for API hashes and 2FA passwords; sessions stored in `runtime/` (gitignored).

## Run

```bash
cp .env.example .env   # Optional: set SRC_API_ID/HASH and DST_API_ID/HASH

# Preview diff without importing
dotnet run --project src/TelegramContactTransfer -- --dry-run

# Sync with custom batching and backup path
dotnet run --project src/TelegramContactTransfer -- --batch-size 50 --delay-ms 1500 --backup backups/contacts.json
```

## Development

```bash
dotnet build
dotnet test
```

## License

MIT
