namespace Yappy.Contracts;

public class TaskMessage
{
    public required Guid TaskId { get; set; }
    public required int DurationSeconds { get; set; }
    public required string FailureMode { get; set; }
    public required string OutputPath { get; set; }
}
