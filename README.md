# JsonTableTransformerService

A .NET 8 Worker Service that consumes JSON messages from RabbitMQ, flattens dynamic JSON structures, and persists the resulting data into dynamically created PostgreSQL tables.

## Overview

`JsonTableTransformerService` is intended for integration scenarios where incoming process data has a dynamic JSON schema and needs to be transformed into a relational, table-oriented structure without creating a fixed C# model for every payload.

The processing pipeline is:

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
   |
   +--> Validate JSON
   +--> Flatten JSON
   +--> Retry persistence
   |
   v
DatabaseService
   |
   v
PostgreSQL

Processing failures
   |
   v
json_dead_letter_queue
```

## Features

- .NET 8 Worker Service architecture.
- Asynchronous message processing with RabbitMQ.
- Recursive flattening of nested JSON objects.
- Indexed flattening of JSON arrays.
- Dynamic PostgreSQL table creation.
- Dapper + Npgsql database access.
- Transactional database writes.
- Polly retry policy with exponential backoff.
- Dead-letter handling for invalid JSON and persistence failures.
- Docker Compose setup for PostgreSQL and RabbitMQ.

## Technology Stack

| Technology | Purpose |
|---|---|
| .NET 8 | Worker Service runtime |
| C# | Application language |
| RabbitMQ 3.12 | Message broker |
| PostgreSQL 15 | Relational storage |
| Dapper | Data access |
| Npgsql | PostgreSQL driver |
| Newtonsoft.Json | JSON parsing |
| Polly | Retry and resilience |
| Serilog | Logging |
| Docker Compose | Local infrastructure |

## Project Structure

```text
JsonTableTransformerService/
├── Helpers/
│   └── JsonFlattener.cs
├── Services/
│   ├── DatabaseService.cs
│   ├── IDatabaseService.cs
│   ├── IJsonProcessor.cs
│   ├── JsonProcessor.cs
│   └── QueueService.cs
├── Properties/
│   └── launchSettings.json
├── Program.cs
├── Worker.cs
├── JsonTableTransformerService.csproj
├── JsonTableTransformerService.sln
├── appsettings.json
├── appsettings.Development.json
└── docker-compose.yml
```

## Processing Flow

### 1. Publish JSON

A producer publishes a JSON message to:

```text
json_processing_queue
```

Example:

```json
{
  "ProcessName": "OrderProcess",
  "Customer": {
    "Id": 1001,
    "Name": "John Doe"
  },
  "Order": {
    "Number": "ORD-10001",
    "Items": [
      {
        "Code": "A100",
        "Quantity": 2
      },
      {
        "Code": "B200",
        "Quantity": 1
      }
    ]
  }
}
```

### 2. Consume the message

`JsonProcessingWorker` consumes messages from RabbitMQ and extracts `ProcessName` from the payload. It then delegates processing to `IJsonProcessor`.

### 3. Validate and flatten JSON

`JsonProcessor` first validates the JSON. Invalid payloads are moved to the dead-letter queue.

`JsonFlattener` converts nested objects and arrays into flat key/value pairs.

For example:

```json
{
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

becomes approximately:

```text
Customer_Name             = John
Customer_Address_City     = Buffalo
Items_0_Code              = A01
Items_0_Quantity          = 2
Items_1_Code              = B02
Items_1_Quantity          = 1
```

Nested properties are joined with `_`, while array elements receive an index such as `_0`, `_1`, etc.

### 4. Persist to PostgreSQL

`DatabaseService` creates the target table if it does not already exist. The table name is derived from `ProcessName`, and columns are generated from the flattened JSON keys.

The current implementation creates dynamic columns as `TEXT` and adds an auto-generated `Id` column.

Conceptually, a generated table looks like:

```sql
CREATE TABLE IF NOT EXISTS "OrderProcess" (
    "Id" SERIAL PRIMARY KEY,
    "ProcessName" TEXT,
    "Customer_Id" TEXT,
    "Customer_Name" TEXT,
    "Order_Number" TEXT,
    "Order_Items_0_Code" TEXT,
    "Order_Items_0_Quantity" TEXT
);
```

Rows are inserted using Dapper parameters inside a PostgreSQL transaction.

### 5. Retry failed persistence

Database operations are protected by Polly with three retry attempts and exponential delays.

If persistence still fails after the retries, the original JSON is sent to the dead-letter queue.

## RabbitMQ Queues

The service uses two durable queues:

| Queue | Purpose |
|---|---|
| `json_processing_queue` | Main JSON processing queue |
| `json_dead_letter_queue` | Invalid or failed messages |

Messages are manually acknowledged after successful processing. Failed messages are rejected without requeueing.

Dead-letter messages contain the original JSON, failure reason, and UTC timestamp.

Example:

```json
{
  "Json": "<original JSON>",
  "Reason": "Database save failed",
  "Timestamp": "2026-08-23T18:00:00Z"
}
```

## Requirements

- .NET 8 SDK
- Docker Desktop or Docker Engine
- Docker Compose

PostgreSQL and RabbitMQ can be started using the included Compose configuration.

## Run Infrastructure

Start PostgreSQL and RabbitMQ:

```bash
docker compose up -d
```

Check the containers:

```bash
docker compose ps
```

Stop the infrastructure:

```bash
docker compose down
```

The Compose setup provides:

| Service | Port | Purpose |
|---|---:|---|
| PostgreSQL | `5432` | Database |
| RabbitMQ AMQP | `5672` | Message broker connection |
| RabbitMQ Management | `15672` | RabbitMQ web management UI |

## Run the Worker

Restore packages:

```bash
dotnet restore
```

Build:

```bash
dotnet build
```

Run:

```bash
dotnet run
```

The worker starts consuming messages from RabbitMQ when the application starts.

## Configuration

The project includes `appsettings.json` with PostgreSQL and RabbitMQ configuration sections.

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

> **Important:** The current `Program.cs` contains connection settings directly in code. For production, move credentials and infrastructure settings to environment-specific configuration or a secret manager.

## Architecture

The application separates the main responsibilities into several components:

### `JsonProcessingWorker`

Long-running hosted worker responsible for consuming messages from RabbitMQ and passing them to the JSON processing layer.

### `QueueService`

Responsible for RabbitMQ connectivity, publishing, consuming, acknowledgements, negative acknowledgements, and dead-letter messages.

### `JsonProcessor`

Coordinates JSON validation, flattening, database persistence, retries, and failure handling.

### `JsonFlattener`

Recursively converts nested JSON objects and arrays into flat dictionaries suitable for relational storage.

### `DatabaseService`

Creates dynamic PostgreSQL tables and inserts flattened rows using Dapper and Npgsql.

### Interfaces

The project defines abstractions including:

- `IJsonProcessor`
- `IQueueService`
- `IDatabaseService`

These provide separation between processing, messaging, and persistence concerns.

## Database Behavior

The current implementation intentionally favors schema flexibility over strict relational typing.

Current behavior:

- Dynamic tables are created on demand.
- Dynamic JSON fields are stored as `TEXT`.
- Each table receives an `Id` primary key.
- Table names are derived from the process name.
- Column names are derived from flattened JSON keys.
- Inserts are executed inside a transaction.
- The first flattened row determines the columns when a table is first created.

### Schema Evolution

If a later message contains new properties that do not exist in an already-created table, the current implementation does not automatically add those columns.

For production workloads with changing JSON schemas, consider implementing explicit schema evolution or using PostgreSQL `JSONB` for portions of the payload that require flexible structure.

## Error Handling

The main failure scenarios are:

1. **Invalid JSON** → message is moved to the dead-letter queue.
2. **Database failure** → Polly retries the operation.
3. **Persistent database failure** → message is moved to the dead-letter queue.
4. **Unexpected processing exception** → message is moved to the dead-letter queue.
5. **Consumer processing failure** → RabbitMQ message is negatively acknowledged without requeueing.

## Security Notes

Do not use the development credentials included in the Docker Compose configuration for production.

Recommended production practices:

- Use environment variables or secret management for credentials.
- Do not commit production passwords to Git.
- Use a dedicated RabbitMQ user instead of `guest`.
- Restrict PostgreSQL and RabbitMQ ports using network/firewall rules.
- Validate dynamic table and column identifiers strictly.
- Use TLS where required by the deployment environment.

## Production Recommendations

Before using the service in a production environment, consider adding:

- Automated unit tests for `JsonFlattener`.
- Integration tests for RabbitMQ and PostgreSQL.
- Message idempotency/deduplication.
- RabbitMQ prefetch and controlled concurrency.
- PostgreSQL bulk insertion for large payloads.
- Dynamic schema migration support.
- Health checks for PostgreSQL and RabbitMQ.
- Metrics for processing latency, throughput, failures, and dead-letter volume.
- Structured logging and correlation IDs.
- Graceful RabbitMQ reconnect handling.
- Containerization of the worker itself with a Dockerfile.
- Centralized configuration using `IOptions<T>`.

## License

No `LICENSE` file is currently included in the repository. Add an appropriate open-source license if this project is intended for public distribution or reuse.
