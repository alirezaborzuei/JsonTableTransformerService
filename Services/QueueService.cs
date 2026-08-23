using System.Text;
using System.Text.Json;
using JsonTableTransformerService.Services;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace JsonTableTransformerService
{
    public class QueueService : IQueueService, IDisposable
    {
        private readonly IConnection _connection;
        private readonly IChannel _channel;
        private readonly string _queueName = "json_processing_queue";
        private readonly string _deadLetterQueue = "json_dead_letter_queue";

        public QueueService(string hostname = "localhost")
        {
            var factory = new ConnectionFactory()
            {
                HostName = hostname,
                Port = 5672,
                UserName = "guest",
                Password = "guest"
            };

            try
            {
                _connection = factory.CreateConnectionAsync().GetAwaiter().GetResult();
                _channel = _connection.CreateChannelAsync().GetAwaiter().GetResult();

                var args = new Dictionary<string, object?>
                {
                    { "x-dead-letter-exchange", "" },
                    { "x-dead-letter-routing-key", _deadLetterQueue }
                };

                _channel.QueueDeclareAsync(queue: _queueName,
                                     durable: true,
                                     exclusive: false,
                                     autoDelete: false,
                                     arguments: args).GetAwaiter().GetResult();

                _channel.QueueDeclareAsync(queue: _deadLetterQueue,
                                     durable: true,
                                     exclusive: false,
                                     autoDelete: false,
                                     arguments: null).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"خطا در اتصال به RabbitMQ: {ex.Message}");
                throw;
            }
        }

        public async Task PublishAsync(string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            var bodyMemory = new ReadOnlyMemory<byte>(body);

            var props = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json"
            };

            // ✅ استفاده از BasicProperties به جای IBasicProperties
            await _channel.BasicPublishAsync<BasicProperties>(
                exchange: "",
                routingKey: _queueName,
                mandatory: false,
                basicProperties: props,
                body: bodyMemory);
        }

        public async Task ConsumeAsync(Func<string, Task> onMessageReceived, CancellationToken cancellationToken = default)
        {
            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.ReceivedAsync += async (model, ea) =>
            {
                var body = ea.Body.ToArray();
                var message = Encoding.UTF8.GetString(body);

                try
                {
                    await onMessageReceived(message);
                    await _channel.BasicAckAsync(deliveryTag: ea.DeliveryTag, multiple: false);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"خطا در پردازش پیام: {ex.Message}");
                    await _channel.BasicNackAsync(deliveryTag: ea.DeliveryTag, multiple: false, requeue: false);
                }
            };

            await _channel.BasicConsumeAsync(queue: _queueName,
                                 autoAck: false,
                                 consumer: consumer);
        }

        public async Task MoveToDeadLetterAsync(string json, string reason)
        {
            var deadLetterData = new
            {
                Json = json,
                Reason = reason,
                Timestamp = DateTime.UtcNow
            };

            var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(deadLetterData));
            var bodyMemory = new ReadOnlyMemory<byte>(body);

            // ✅ استفاده از BasicProperties به جای IBasicProperties
            await _channel.BasicPublishAsync<BasicProperties>(
                exchange: "",
                routingKey: _deadLetterQueue,
                mandatory: false,
                basicProperties: null,
                body: bodyMemory);
        }

        public void Dispose()
        {
            _channel?.CloseAsync();
            _connection?.CloseAsync();
        }
    }
}