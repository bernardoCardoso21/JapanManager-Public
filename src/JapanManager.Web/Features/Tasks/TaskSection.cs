namespace JapanManager.Web.Features.Tasks;

public class TaskSection
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public int SortOrder { get; set; }
}
