namespace JsonTableTransformerService.Services
{
    public interface IJsonProcessor
    {
        Task<bool> ProcessJsonAsync(string json, string processName);
    }
}
