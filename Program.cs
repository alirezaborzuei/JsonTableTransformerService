using JsonTableTransformerService.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace JsonTableTransformerService
{
    public class Program
    {
        public static void Main(string[] args)
        {
            try
            {
                CreateHostBuilder(args).Build().Run();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"خطای بحرانی در اجرای سرویس: {ex.Message}");
            }
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            new HostBuilder()
                .ConfigureServices((hostContext, services) =>
                {
                    var connectionString = "Host=localhost;Database=JsonTables;Username=postgres;Password=123456";
                    var rabbitMqHost = "localhost";

                    services.AddSingleton<IDatabaseService>(sp =>
                        new DatabaseService(connectionString));

                    services.AddSingleton<IQueueService>(sp =>
                        new QueueService(rabbitMqHost));

                    // ✅ تغییر از Scoped به Singleton
                    services.AddSingleton<IJsonProcessor, JsonProcessor>();
                    services.AddSingleton<IHostedService, JsonProcessingWorker>();
                });
    }
}