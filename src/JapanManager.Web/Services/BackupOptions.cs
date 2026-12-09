namespace JapanManager.Web.Services;

public sealed class BackupOptions
{
    public string Path { get; set; } = "App_Data/backups";

    public bool Enabled { get; set; } = true;

    public int Keep { get; set; } = 14;
}
