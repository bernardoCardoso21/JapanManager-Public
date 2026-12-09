namespace JapanManager.Web.Features.Documents;

public enum ExpiryLevel
{
    None,
    Notice,
    Urgent,
    Expired,
}

public sealed record DocumentFilter(DocumentStatus? Status = null, bool ExpiringOnly = false);

public sealed record DocumentItem(Document Document, ExpiryLevel Level, bool IsExpired);

public sealed record DocumentGroup(DocumentCategory Category, IReadOnlyList<DocumentItem> Documents);
