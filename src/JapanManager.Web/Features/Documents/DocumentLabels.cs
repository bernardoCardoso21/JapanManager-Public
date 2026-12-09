namespace JapanManager.Web.Features.Documents;

public static class DocumentLabels
{
    public static string Label(this DocumentCategory category) => category switch
    {
        DocumentCategory.Identity => "Identity",
        DocumentCategory.VisaAndImmigration => "Visa & Immigration",
        DocumentCategory.School => "School",
        DocumentCategory.TaxAndFinance => "Tax & Finance",
        DocumentCategory.Health => "Health",
        DocumentCategory.Employment => "Employment",
        DocumentCategory.Housing => "Housing",
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };
}
