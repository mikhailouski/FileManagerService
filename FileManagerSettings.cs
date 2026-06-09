namespace FileManagerService;

public class FileManagerSettings
{
    public string SourcePath { get; set; } = string.Empty;
    public string ArchivePath { get; set; } = string.Empty;
    public int MoveDelayHours { get; set; } = 1;
    public int RetentionDays { get; set; } = 7;
    public int PollingIntervalSeconds { get; set; } = 300;
}
