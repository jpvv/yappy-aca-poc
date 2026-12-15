namespace Yappy.Contracts;

public enum TaskStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3
}

public enum ProcessResult
{
    Completed,
    AlreadyCompleted,
    Interrupted
}
