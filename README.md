# JsonTableTransformerService

A .NET 8 Worker Service that consumes JSON messages from RabbitMQ, validates and flattens nested JSON, and persists the resulting rows into PostgreSQL tables.

## Overview

`JsonTableTransformerService` is designed for asynchronous JSON-to-table processing. Messages are placed on a durable RabbitMQ queue and processed by a background worker. Each valid JSON payload is flattened into a tabular structure and stored in PostgreSQL using Dapper and Npgsql.

The current implementation also provides a dead-letter queue for invalid JSON and messages that cannot be persisted successfully. Database persistence uses a transaction and Polly retries failed database operations up to three times with exponential backoff.

## Architecture

```text
Producer
   |
   v
RabbitMQ
json_processing_queue
   |
   v
JsonProcessingWorker
   |
   v
JsonProcessor
   |\
   | +--> JSON validation
   | +--> JSON flattening
   | +--> Polly retry policy
   |
   v
DatabaseService
   |
   v
PostgreSQL

Failures
   |
   v
json_dead_letter_queue
```

The worker is registered as a hosted service, while the database, queue, and JSON processor services are registered as singletons. The application is a standard .NET Worker Service targeting .NET 8. fileciteturn6file0 fileciteturn5file0

## Main Components

### `JsonProcessingWorker`

The background worker continuously consumes messages from RabbitMQ. For each message it attempts to read `ProcessName` from the JSON payload, then delegates processing to `IJsonProcessor`. Successful processing results in an acknowledgement; failures are rejected without requeueing. fileciteturn14file0

### `JsonProcessor`

`JsonProcessor` coordinates validation, transformation, retry, and persistence:

1. Validate the incoming JSON.
2. Send invalid JSON to the dead-letter queue.
3. Flatten nested objects and arrays with `JsonFlattener`.
4. Persist the flattened rows through `DatabaseService`.
5. Retry database failures three times using exponential backoff.
6. Send failed messages to the dead-letter queue when persistence cannot complete. fileciteturn8file0

### `JsonFlattener`

The flattener converts nested JSON into dictionaries suitable for relational storage.

For example:

```json
{
  "ProcessName": "Order",
  "Customer": {
    "Name": "John",
    "Address": {
      "City": "Buffalo"
    }
  },
  "Items": [
    { "Code": "A01", "Quantity": 2 },
    { "Code": "B02", "Quantity": 1 }
  ]
}
```

is represented approximately as:

```text
ProcessName       = Order
Customer_Name     = John
Customer_Address_City = Buffalo
Items_0_Code      = A01
Items_0_Quantity  = 2
Items_1_Code      = B02
Items_1_Quantity  = 1
```

Nested object properties are joined with `_`. Array elements are indexed with `_0`, `_1`, and so on. Primitive array values are stored using the indexed key. fileciteturn10file0

### `DatabaseService`

`DatabaseService` uses Npgsql and Dapper to write the flattened data to PostgreSQL. If the target table does not exist, it is created with an `Id` identity column and text columns based on the first flattened row. Rows are inserted inside a PostgreSQL transaction and the transaction is rolled back if an error occurs. fileciteturn9file0

### `QueueService`

`QueueService` manages RabbitMQ connectivity and defines two durable queues:

- `json_processing_queue` — main processing queue.
- `json_dead_letter_queue` — failed or invalid messages.

Published JSON messages use UTF-8 encoding and `application/json` content type. Consumer acknowledgements are manual. fileciteturn11file0

## Technology Stack

- **.NET 8** Worker Service
- **C#**
- **RabbitMQ** 3.12
- **PostgreSQL** 15
- **Npgsql**
- **Dapper**
- **Newtonsoft.Json**
- **Polly**
- **Serilog Console/File sinks**

The project file targets `net8.0` and includes Dapper, Npgsql, Newtonsoft.Json, Polly, RabbitMQ.Client, and Serilog packages. fileciteturn5file0

## Project Structure

```text
JsonTableTransformerService/
├── Helpers/
│   └── JsonFlattener.cs
├── Services/
│   ├── JsonProcessor.cs
│   ├── DatabaseService.cs
│   └── QueueService.cs
├── Program.cs
├── Worker.cs
├── JsonTableTransformerService.csproj
├── JsonTableTransformerService.sln
├── appsettings.json
├── appsettings.Development.json
└── docker-compose.yml
```

## Requirements

- .NET 8 SDK
- Docker Desktop or Docker Engine with Docker Compose
- PostgreSQL 15 (or the supplied Docker Compose configuration)
- RabbitMQ 3.12 (or the supplied Docker Compose configuration)

## Running Dependencies with Docker Compose

The repository includes a Docker Compose configuration for PostgreSQL and RabbitMQ. PostgreSQL is exposed on port `5432`; RabbitMQ exposes AMQP on `5672` and its management UI on `15672`. Persistent Docker volumes are configured for both services. fileciteturn15file0

Start the infrastructure with:

```bash
docker compose up -d
```

Check the containers with:

```bash
docker compose ps
```

Stop them with:

```bash
docker compose down
```

## Configuration

The current `appsettings.json` defines a PostgreSQL connection string and RabbitMQ settings. fileciteturn16file0

Example:

```json
{
  "ConnectionStrings": {
    "PostgreSQL": "Host=localhost;Database=JsonTables;Username=postgres;Password=YOUR_PASSWORD"
  },
  "RabbitMQ": {
    "HostName": "localhost",
    "Port": 5672,
    "UserName": "guest",
    "Password": "guest"
  }
}
```

> **Security:** Do not commit real passwords, connection strings, or production credentials to source control. Prefer environment variables, .NET User Secrets for development, or a managed secret store in production.

## Build and Run

Restore dependencies and build the project:

```bash
dotnet restore
dotnet build
```

Run the worker:

```bash
dotnet run
```

The application starts the hosted worker and begins consuming messages from RabbitMQ. The worker logs when it starts and when messages are received. fileciteturn14file0

## Publishing a Message

A producer should publish a UTF-8 JSON message to RabbitMQ using the routing key:

```text
json_processing_queue
```

A typical payload can contain a `ProcessName` property:

```json
{
  "ProcessName": "CustomerImport",
  "Customer": {
    "Id": 1001,
    "Name": "John Doe"
  },
  "Orders": [
    {
      "Id": 5001,
      "Amount": 125.50
    },
    {
      "Id": 5002,
      "Amount": 80.00
    }
  ]
}
```

`ProcessName` is used as the target table name by the processing flow. The database service creates the table when necessary and inserts the flattened records. fileciteturn8file0 fileciteturn9file0

## Processing and Failure Handling

### Invalid JSON

If a message cannot be parsed as JSON, it is not processed and is sent to the dead-letter queue with the reason `Invalid JSON`. fileciteturn8file0

### Database failure

Database persistence is protected by a Polly retry policy with three retries and exponential delays. If all retries fail, the original JSON is sent to the dead-letter queue. fileciteturn8file0

### Dead-letter payload

Dead-letter messages contain:

```json
{
  "Json": "<original JSON>",
  "Reason": "<failure reason>",
  "Timestamp": "<UTC timestamp>"
}
```

The dead-letter queue is durable and is intended to preserve failed messages for later inspection or recovery. fileciteturn11file0

## Database Model

For each processed table, the service currently creates a structure similar to:

```sql
CREATE TABLE IF NOT EXISTS "ProcessName" (
    "Id" SERIAL PRIMARY KEY,
    "Column1" TEXT,
    "Column2" TEXT,
    "Column3" TEXT
);
```

All dynamically generated JSON columns are currently stored as `TEXT`. The first flattened row determines the columns used when the table is initially created. fileciteturn9file0

## Important Implementation Notes

- The current `Program.cs` contains hard-coded PostgreSQL and RabbitMQ connection settings. These should be moved to configuration before production deployment. fileciteturn6file0
- `appsettings.json` currently specifies RabbitMQ port `15672`, while `QueueService` connects to RabbitMQ using AMQP port `5672`. The application should use `5672` for the queue connection; `15672` is the management UI port. fileciteturn16file0 fileciteturn11file0
- Dynamic table and column names require careful validation. The current database service removes double quotes and semicolons from the table name and quotes identifiers, but production implementations should use a stronger identifier-validation strategy.
- The current schema-generation approach uses the first row's keys. If later messages contain new fields for an existing table, schema evolution is not automatically handled.
- The current implementation stores values as text. A future version could infer PostgreSQL types or use a configurable schema.
- Add automated tests for JSON flattening, invalid payloads, schema changes, retry behavior, and dead-letter processing before production use.

## Recommended Production Improvements

1. Move all credentials and connection strings to secure configuration.
2. Add structured configuration binding with `IOptions<T>`.
3. Add unit and integration tests.
4. Add idempotency or message deduplication where required.
5. Add RabbitMQ prefetch/concurrency controls for higher throughput.
6. Add PostgreSQL bulk insertion for large payloads.
7. Add schema migration/versioning when JSON structures change.
8. Improve table/column identifier validation.
9. Add health checks and operational metrics.
10. Add graceful RabbitMQ reconnect handling.
11. Add Dockerfile support for running the Worker Service itself in containers.
12. Separate infrastructure configuration from application code.

## License

No license file is currently documented in this README. Add an appropriate `LICENSE` file if this repository is intended for public reuse.
