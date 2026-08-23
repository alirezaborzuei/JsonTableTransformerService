namespace JsonTableTransformerService.Services
{
    public interface IDatabaseService
    {
        Task<bool> SaveTableDataAsync(List<Dictionary<string, object>> rows, string tableName);
    }

    public interface IQueueService
    {
        Task PublishAsync(string json);
        Task ConsumeAsync(Func<string, Task> onMessageReceived, CancellationToken cancellationToken = default);
        Task MoveToDeadLetterAsync(string json, string reason);
    }
}