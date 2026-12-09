namespace JapanManager.Web.Features.Documents;

public class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public DocumentCategory Category { get; set; } = DocumentCategory.Identity;

    public DocumentStatus Status { get; set; } = DocumentStatus.Needed;

    public DateOnly? IssueDate { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    // Free text, or a link to the user's own cloud drive. Files are never stored.
    public string? Location { get; set; }

    public string? Notes { get; set; }
}
