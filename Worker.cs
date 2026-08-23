using JsonTableTransformerService.Services;
using Newtonsoft.Json.Linq;

namespace JsonTableTransformerService
{
    public class JsonProcessingWorker : BackgroundService
    {
        private readonly IJsonProcessor _processor;
        private readonly IQueueService _queue;
        private readonly ILogger<JsonProcessingWorker> _logger;

        public JsonProcessingWorker(IJsonProcessor processor, IQueueService queue, ILogger<JsonProcessingWorker> logger)
        {
            _processor = processor;
            _queue = queue;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("🚀 Worker شروع به کار کرد");

            try
            {
                await _queue.ConsumeAsync(async (json) =>
                {
                    string processName = "UnknownProcess";
                    try
                    {
                        var obj = JObject.Parse(json);
                        processName = obj["ProcessName"]?.ToString() ?? "Unnamed";
                    }
                    catch { }

                    _logger.LogInformation("📥 دریافت JSON برای فرایند: {ProcessName}", processName);
                    await _processor.ProcessJsonAsync(json, processName);
                }, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "خطا در مصرف پیام‌ها");
            }

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
    }
}