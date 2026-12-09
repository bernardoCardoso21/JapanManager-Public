namespace JapanManager.Web.Features.Expenses;

public class Category
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public bool CountsTowardDaily { get; set; }

    public int SortOrder { get; set; }
}
