using JsonTableTransformerService.Helpers;
using JsonTableTransformerService.Services;
using Polly;
using Serilog;

namespace JsonTableTransformerService
{
    public class JsonProcessor : IJsonProcessor
    {
        private readonly IDatabaseService _dbService;
        private readonly IQueueService _queueService;

        public JsonProcessor(IDatabaseService dbService, IQueueService queueService)
        {
            _dbService = dbService;
            _queueService = queueService;
        }

        public async Task<bool> ProcessJsonAsync(string json, string processName)
        {
            try
            {
                if (!IsValidJson(json))
                {
                    Log.Error("JSON نامعتبر برای فرایند {ProcessName}", processName);
                    await _queueService.MoveToDeadLetterAsync(json, "Invalid JSON");
                    return false;
                }

                var flattenedData = JsonFlattener.FlattenJson(json);

                var retryPolicy = Policy
                    .Handle<Exception>()
                    .WaitAndRetryAsync(3, retryAttempt =>
                        TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                        onRetry: (ex, time) =>
                        {
                            Log.Warning("خطا در ذخیره‌سازی، تلاش مجدد... {Error}", ex.Message);
                        });

                bool saved = await retryPolicy.ExecuteAsync(async () =>
                {
                    return await _dbService.SaveTableDataAsync(flattenedData, processName);
                });

                if (saved)
                {
                    Log.Information("✅ داده‌های فرایند {ProcessName} با موفقیت ذخیره شد", processName);
                    return true;
                }
                else
                {
                    await _queueService.MoveToDeadLetterAsync(json, "Database save failed");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "خطای بحرانی در پردازش JSON برای {ProcessName}", processName);
                await _queueService.MoveToDeadLetterAsync(json, ex.Message);
                return false;
            }
        }

        private bool IsValidJson(string json)
        {
            try
            {
                Newtonsoft.Json.Linq.JToken.Parse(json);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}