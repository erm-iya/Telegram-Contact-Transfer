using TelegramContactTransfer;
using Xunit;

namespace TelegramContactTransfer.Tests;

public sealed class ContactPlannerTests
{
    [Fact]
    public void NormalizePhone_StripsFormatting()
    {
        Assert.Equal("989123456789", ContactPlanner.NormalizePhone("+98 912-345-6789"));
        Assert.Equal(string.Empty, ContactPlanner.NormalizePhone("   "));
    }

    [Fact]
    public void BuildPlan_DeduplicatesAndSkipsExistingDestinationContacts()
    {
        var source = new[]
        {
            new ContactRecord("+1 (555) 111-2222", "Alice", "One"),
            new ContactRecord("15551112222", "Alice Dup", "One"),
            new ContactRecord("+1 555 333 4444", "Bob", "Two"),
            new ContactRecord("", "NoPhone", ""),
        };
        var dest = new[]
        {
            new ContactRecord("1-555-333-4444", "Bob", "Existing"),
        };

        var plan = ContactPlanner.BuildPlan(source, dest);

        Assert.Equal(2, plan.SourceContacts.Count);
        Assert.Single(plan.ToImport);
        Assert.Equal("15551112222", plan.ToImport[0].Phone);
        Assert.Single(plan.SkippedDuplicates);
        Assert.Equal("15553334444", plan.SkippedDuplicates[0].Phone);
    }

    [Fact]
    public void Chunk_SplitsContactsAndRejectsInvalidSize()
    {
        var items = Enumerable.Range(1, 5)
            .Select(i => new ContactRecord($"100{i}", $"U{i}", ""))
            .ToList();

        var chunks = ContactPlanner.Chunk(items, 2);
        Assert.Equal(3, chunks.Count);
        Assert.Equal(2, chunks[0].Count);
        Assert.Single(chunks[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => ContactPlanner.Chunk(items, 0));
    }

    [Fact]
    public void SerializeBackup_ProducesValidJson()
    {
        var json = ContactPlanner.SerializeBackup([new ContactRecord("12345", "Sara", "K")]);
        Assert.Contains("12345", json);
        Assert.Contains("Sara", json);
    }
}
