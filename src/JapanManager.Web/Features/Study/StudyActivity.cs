namespace JapanManager.Web.Features.Study;

public class StudyActivity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public int SortOrder { get; set; }
}
