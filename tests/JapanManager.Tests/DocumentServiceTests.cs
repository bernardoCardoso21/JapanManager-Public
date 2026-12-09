using JapanManager.Web.Features.Documents;
using JapanManager.Web.Features.Settings;
using JapanManager.Web.Services;

namespace JapanManager.Tests;

public sealed class DocumentServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 8);

    private readonly TestDatabase _database = new();
    private readonly DocumentService _service;

    public DocumentServiceTests()
    {
        var userClock = new UserClock(new FixedTimeProvider(Now), new SettingsService(_database));
        _service = new DocumentService(_database, userClock);
    }

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData(91, ExpiryLevel.None)]
    [InlineData(90, ExpiryLevel.Notice)]
    [InlineData(31, ExpiryLevel.Notice)]
    [InlineData(30, ExpiryLevel.Notice)]
    [InlineData(8, ExpiryLevel.Notice)]
    [InlineData(7, ExpiryLevel.Urgent)]
    [InlineData(0, ExpiryLevel.Urgent)]
    [InlineData(-1, ExpiryLevel.Expired)]
    public void GetExpiryLevel_AtBoundary_ReturnsLevel(int days, ExpiryLevel expected)
    {
        var document = NewDocument("Passport", DocumentStatus.Have, days);

        Assert.Equal(expected, DocumentService.GetExpiryLevel(document, Today));
    }

    [Theory]
    [InlineData(DocumentStatus.Needed, false)]
    [InlineData(DocumentStatus.Requested, false)]
    [InlineData(DocumentStatus.Have, true)]
    [InlineData(DocumentStatus.Submitted, true)]
    [InlineData(DocumentStatus.Expired, false)]
    public void GetExpiryLevel_ByStatus_WarnsOnlyForHaveAndSubmitted(DocumentStatus status, bool warns)
    {
        var document = NewDocument("Passport", status, 5);

        Assert.Equal(warns ? ExpiryLevel.Urgent : ExpiryLevel.None, DocumentService.GetExpiryLevel(document, Today));
    }

    [Fact]
    public void GetExpiryLevel_NoExpiryDate_ReturnsNone() =>
        Assert.Equal(
            ExpiryLevel.None,
            DocumentService.GetExpiryLevel(NewDocument("Diploma", DocumentStatus.Have, null), Today));

    [Theory]
    [InlineData(DocumentStatus.Have, -1, true)]
    [InlineData(DocumentStatus.Have, 0, false)]
    [InlineData(DocumentStatus.Needed, -1, true)]
    [InlineData(DocumentStatus.Expired, 30, true)]
    [InlineData(DocumentStatus.Expired, null, true)]
    [InlineData(DocumentStatus.Have, null, false)]
    public void IsExpired_ByStatusOrDate_ReturnsExpected(DocumentStatus status, int? days, bool expected) =>
        Assert.Equal(expected, DocumentService.IsExpired(NewDocument("Passport", status, days), Today));

    [Theory]
    [InlineData("2027-01-01", "2026-12-31", false)]
    [InlineData("2027-01-01", "2027-01-01", true)]
    [InlineData("2027-01-01", "2028-01-01", true)]
    public async Task SaveAsync_IssueAndExpiry_RejectsExpiryBeforeIssue(string issue, string expiry, bool saved)
    {
        var document = NewDocument("Passport", DocumentStatus.Have, null);
        document.IssueDate = DateOnly.Parse(issue, System.Globalization.CultureInfo.InvariantCulture);
        document.ExpiryDate = DateOnly.Parse(expiry, System.Globalization.CultureInfo.InvariantCulture);

        var errors = await _service.SaveAsync(document, CancellationToken.None);

        Assert.Equal(saved ? [] : [nameof(Document.ExpiryDate)], errors.Select(error => error.Field));
        Assert.Equal(saved, await _service.FindAsync(document.Id, CancellationToken.None) is not null);
    }

    [Fact]
    public async Task SaveAsync_BlankName_IsRejected()
    {
        var errors = await _service.SaveAsync(NewDocument("  ", DocumentStatus.Have, null), CancellationToken.None);

        Assert.Equal(nameof(Document.Name), Assert.Single(errors).Field);
    }

    [Fact]
    public async Task SaveAsync_ExistingDocument_UpdatesAndTrims()
    {
        var document = NewDocument("Passport", DocumentStatus.Needed, null);
        await _service.SaveAsync(document, CancellationToken.None);
        document.Name = " Passport (new) ";
        document.Location = "  ";

        await _service.SaveAsync(document, CancellationToken.None);

        var saved = await _service.FindAsync(document.Id, CancellationToken.None);
        Assert.Equal(("Passport (new)", null), (saved?.Name, saved?.Location));
        Assert.Single(await GetItemsAsync(new DocumentFilter()));
    }

    [Fact]
    public async Task SetStatusAsync_ExistingDocument_ChangesOnlyStatus()
    {
        var document = NewDocument("Passport", DocumentStatus.Needed, 20);
        await _service.SaveAsync(document, CancellationToken.None);

        await _service.SetStatusAsync(document.Id, DocumentStatus.Have, CancellationToken.None);

        var item = Assert.Single(await GetItemsAsync(new DocumentFilter()));
        Assert.Equal(
            (DocumentStatus.Have, Today.AddDays(20), ExpiryLevel.Notice),
            (item.Document.Status, item.Document.ExpiryDate, item.Level));
    }

    [Fact]
    public async Task DeleteAsync_ExistingDocument_RemovesIt()
    {
        var document = NewDocument("Passport", DocumentStatus.Have, null);
        await _service.SaveAsync(document, CancellationToken.None);

        await _service.DeleteAsync(document.Id, CancellationToken.None);

        Assert.Empty(await GetItemsAsync(new DocumentFilter()));
    }

    [Fact]
    public async Task GetGroupsAsync_SeveralCategories_GroupsInCategoryOrderAndSortsByName()
    {
        var lease = NewDocument("Lease", DocumentStatus.Have, null);
        lease.Category = DocumentCategory.Housing;
        await SaveAsync(lease, NewDocument("passport", DocumentStatus.Have, null), NewDocument("ID card", DocumentStatus.Have, null));

        var groups = await _service.GetGroupsAsync(new DocumentFilter(), CancellationToken.None);

        Assert.Equal([DocumentCategory.Identity, DocumentCategory.Housing], groups.Select(group => group.Category));
        Assert.Equal(["ID card", "passport"], groups[0].Documents.Select(item => item.Document.Name));
    }

    [Fact]
    public async Task GetGroupsAsync_Filters_LimitByStatusAndExpiry()
    {
        await SaveAsync(
            NewDocument("Soon", DocumentStatus.Have, 90),
            NewDocument("Past", DocumentStatus.Submitted, -40),
            NewDocument("Later", DocumentStatus.Have, 91),
            NewDocument("Wanted", DocumentStatus.Needed, 5),
            NewDocument("Old", DocumentStatus.Expired, -5));

        var expiring = await GetItemsAsync(new DocumentFilter(ExpiringOnly: true));
        var have = await GetItemsAsync(new DocumentFilter(DocumentStatus.Have));

        Assert.Equal(["Past", "Soon"], expiring.Select(item => item.Document.Name));
        Assert.Equal(["Later", "Soon"], have.Select(item => item.Document.Name));
    }

    [Theory]
    [InlineData("https://drive.example.com/passport", true)]
    [InlineData("HTTP://example.com", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,<script>alert(1)</script>", false)]
    [InlineData("file:///C:/scans/passport.pdf", false)]
    [InlineData("//example.com/passport", false)]
    [InlineData("example.com/passport", false)]
    [InlineData("Blue folder in the desk", false)]
    [InlineData(null, false)]
    public void IsWebLink_LocationText_AcceptsOnlyAbsoluteHttpUrls(string? location, bool expected) =>
        Assert.Equal(expected, WebLink.IsWebLink(location));

    private static Document NewDocument(string name, DocumentStatus status, int? days) => new()
    {
        Name = name,
        Status = status,
        ExpiryDate = days is { } value ? Today.AddDays(value) : null,
    };

    private async Task SaveAsync(params Document[] documents)
    {
        foreach (var document in documents)
        {
            Assert.Empty(await _service.SaveAsync(document, CancellationToken.None));
        }
    }

    private async Task<IReadOnlyList<DocumentItem>> GetItemsAsync(DocumentFilter filter) =>
        (await _service.GetGroupsAsync(filter, CancellationToken.None))
            .SelectMany(group => group.Documents)
            .ToList();
}
