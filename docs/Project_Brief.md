# Project Brief: Resilient Medical Sync Gateway

**Stack:** C# / .NET 8 | AWS Free Tier | Terraform IaC

---

## 1. Professional Context & Objective

A high-performance backend engine demonstrating expertise in C# distributed systems, multi-threaded queue management, and remote service integration.

**Core goal:** Ingest medical telemetry at scale, process it concurrently, and sync reliably to a remote EHR (Electronic Health Record) system with full resilience guarantees.

---

## 2. Technical Stack

| Concern        | Technology                                           |
| -------------- | ---------------------------------------------------- |
| Language       | C# / .NET 8                                          |
| Architecture   | Producer-Consumer via `System.Threading.Channels`    |
| Concurrency    | `Parallel.ForEachAsync` (MaxDegreeOfParallelism: 10) |
| Resilience     | Polly (Retry + Circuit Breaker + Fallback)           |
| Logging        | Serilog (structured, thread-aware)                   |
| Storage        | AWS DynamoDB (Free Tier: 5 RCU / 5 WCU)              |
| Ingestion      | AWS Lambda (optional edge ingestion)                 |
| Infrastructure | Terraform (IaC)                                      |

---

## 3. Architecture Overview

```
[Mobile App / Client]
        │
        ▼ POST /telemetry (JSON)
┌───────────────────────┐
│   Minimal API Layer   │  ← Returns 202 Accepted immediately
│  (Producer)           │
└──────────┬────────────┘
           │ WriteAsync()
           ▼
┌───────────────────────┐
│  Bounded Channel      │  ← Capacity: 10,000 | FullMode: Wait
│  Channel<Telemetry>   │
└──────────┬────────────┘
           │ ReadAllAsync()
           ▼
┌───────────────────────┐
│  Background Worker    │  ← Parallel.ForEachAsync (×10)
│  (Consumer / Engine)  │
│   • Validate          │
│   • Transform         │
│   • Persist to Dynamo │
└──────────┬────────────┘
           │ HttpClient (Polly-wrapped)
           ▼
┌───────────────────────┐         ┌──────────────────────┐
│  Polly Resilience     │──────►  │  Remote EHR API      │
│  • Retry (3x, exp.)   │         │  https://remote-ehr  │
│  • Circuit Breaker    │         └──────────────────────┘
│  • Fallback → DLQ     │
└───────────────────────┘
           │ on failure
           ▼
┌───────────────────────┐
│  Dead Letter Store    │  ← DynamoDB table: failed-packets
│  + Serilog Alert      │
└───────────────────────┘
```

---

## 4. Component Specifications

### A. Producer — Minimal API

- **Endpoint:** `POST /telemetry`
- **Payload:**
  ```json
  {
    "patientId": "P-001",
    "heartRate": 78,
    "oxygenLevel": 98.5,
    "timestamp": "2026-03-11T10:00:00Z"
  }
  ```
- **Behavior:** Write to bounded channel → return `202 Accepted` without awaiting processing.
- **Validation:** Basic model validation at the API boundary (FluentValidation or DataAnnotations).

### B. Engine — Background Worker Service

- Implements `BackgroundService`, runs as a hosted service.
- Reads from the channel via `ReadAllAsync()`.
- Processes records in parallel: `Parallel.ForEachAsync` with `MaxDegreeOfParallelism = 10`.
- Enriches records: adds `ProcessedAt`, `WorkerThreadId`, `SyncStatus`.
- Writes final result to DynamoDB.

### C. Resilience Layer — Polly

| Policy          | Configuration                                            |
| --------------- | -------------------------------------------------------- |
| Retry           | 3 attempts, exponential backoff: 2s → 4s → 8s            |
| Circuit Breaker | Trip on 5 consecutive failures, break for 30 seconds     |
| Fallback        | Log to Serilog, write to `failed-packets` DynamoDB table |

- Circuit state transitions logged with full context: `[CLOSED → OPEN → HALF-OPEN → CLOSED]`

### D. Observability — Serilog

Structured log fields per record:

- `ThreadId`, `PatientId`, `CircuitState`, `AttemptNumber`, `Elapsed`, `SyncStatus`

Output sinks: **Console** (dev) + **AWS CloudWatch Logs** (prod, optional).

### E. Infrastructure — Terraform

Two DynamoDB tables:

- `telemetry-records` — primary sync store (PAY_PER_REQUEST or 5 RCU/WCU free tier)
- `failed-packets` — dead letter queue for unrecoverable failures

---

## 5. Data Models

```csharp
// Inbound telemetry
record PatientTelemetry(
    string PatientId,
    int HeartRate,
    double OxygenLevel,
    DateTime Timestamp
);

// Enriched sync record (persisted to DynamoDB)
record SyncRecord(
    string RecordId,       // GUID
    string PatientId,
    int HeartRate,
    double OxygenLevel,
    DateTime Timestamp,
    DateTime ProcessedAt,
    int WorkerThreadId,
    string SyncStatus      // "Success" | "Failed" | "DeadLettered"
);
```

---

## 6. Project Structure

```
MediSync/
├── MediSync.Api/                  # Minimal API + DI setup
│   ├── Program.cs
│   ├── Endpoints/
│   │   └── TelemetryEndpoints.cs
│   └── Models/
│       └── PatientTelemetry.cs
├── MediSync.Worker/               # BackgroundService (Consumer)
│   ├── TelemetryWorker.cs
│   └── EhrSyncService.cs          # HttpClient + Polly
├── MediSync.Infrastructure/       # DynamoDB client, config
│   ├── DynamoDbRepository.cs
│   └── PollyPolicies.cs
├── MediSync.Tests/                # Unit + integration tests
│   ├── TelemetryWorkerTests.cs
│   └── PollyResilienceTests.cs
├── terraform/
│   ├── main.tf
│   ├── variables.tf
│   └── outputs.tf
├── docs/
│   └── Project_Brief.md
└── MediSync.sln
```

---

## 7. Implementation Phases

### Phase 1 — Core Pipeline (Week 1)

- [ ] Solution scaffold: API + Worker + Infrastructure projects
- [ ] `PatientTelemetry` model and `POST /telemetry` endpoint
- [ ] Bounded `Channel<PatientTelemetry>` as singleton DI registration
- [ ] `BackgroundService` reading from channel with `Parallel.ForEachAsync`
- [ ] Basic Serilog structured logging (console sink)

### Phase 2 — Resilience & Remote Sync (Week 2)

- [ ] Mock EHR HTTP client (`https://remote-ehr.ch/api/sync`)
- [ ] Polly `AsyncPolicyWrap`: Retry + Circuit Breaker
- [ ] Fallback handler: dead letter path + Serilog alert
- [ ] Circuit state logging (`Closed / Open / Half-Open`)

### Phase 3 — Storage & Infrastructure (Week 3)

- [ ] AWS DynamoDB integration via `AWSSDK.DynamoDBv2`
- [ ] `DynamoDbRepository` for writing `SyncRecord` on success
- [ ] `DynamoDbRepository` for writing to `failed-packets` on fallback
- [ ] Terraform `main.tf` provisioning both DynamoDB tables

### Phase 4 — Testing & Hardening (Week 4)

- [ ] Unit tests: worker logic, Polly policy behavior
- [ ] Load simulation: fire 10k+ requests, verify channel back-pressure
- [ ] Chaos test: simulate EHR outage, verify circuit opens and recovers
- [ ] Optional: AWS Lambda edge ingestion layer
- [ ] Optional: CloudWatch Logs sink for Serilog

---

## 8. Key Engineering Decisions

| Decision               | Choice                                 | Rationale                                              |
| ---------------------- | -------------------------------------- | ------------------------------------------------------ |
| Channel full mode      | `BoundedChannelFullMode.Wait`          | Back-pressures producers rather than dropping data     |
| Parallelism degree     | 10                                     | Balances throughput vs. connection pool exhaustion     |
| Circuit break duration | 30s                                    | Allows remote service recovery without thundering herd |
| DynamoDB billing       | PAY_PER_REQUEST or Free Tier 5 RCU/WCU | Zero cost for demo/dev workloads                       |
| Project separation     | API / Worker / Infrastructure          | Enables independent deployment and testing             |

---

## 9. Claude Code Prompt (Implementation Kickoff)

### 9a. Core System (Phases 1 & 2, no AWS required)

> **Act as a Senior Backend Architect. Build the 'Medical Sync Gateway' in C# .NET 8 following this specification:**
>
> 1. **Solution structure:** Three projects — `MediSync.Api`, `MediSync.Worker`, `MediSync.Infrastructure` — plus a test project `MediSync.Tests`.
> 2. **API:** Minimal API endpoint `POST /telemetry` accepting `PatientTelemetry { PatientId, HeartRate, OxygenLevel, Timestamp }`. Register a singleton `Channel<PatientTelemetry>` with capacity 10,000 and `BoundedChannelFullMode.Wait`. Return `202 Accepted` immediately.
> 3. **Worker:** `BackgroundService` consuming the channel via `ReadAllAsync()` and processing with `Parallel.ForEachAsync` at `MaxDegreeOfParallelism = 10`. Each record must be enriched (add `RecordId` as GUID, `ProcessedAt`, `WorkerThreadId`, `SyncStatus`) and passed to the repository.
> 4. **Repository (in-memory for now):** Define an `ISyncRepository` interface with `SaveAsync(SyncRecord record)` and `SaveFailedAsync(SyncRecord record)` methods. Implement it with `InMemorySyncRepository` using two `ConcurrentBag<SyncRecord>` collections — one for successful syncs, one for dead-lettered records. **This interface will be swapped for DynamoDB in Phase 3 without changing any other code.**
> 5. **Resilience:** Polly `AsyncPolicyWrap` wrapping the `HttpClient`: Retry (3 attempts, exponential backoff 2s/4s/8s) + Circuit Breaker (5 failures, 30s break). Fallback calls `repository.SaveFailedAsync()` and logs via Serilog.
> 6. **Mock EHR:** HTTP target is `https://remote-ehr.ch/api/sync` — use `HttpClientFactory`. Inject a `DelegatingHandler` that randomly returns `500 Internal Server Error` ~30% of the time to simulate failures and exercise the Polly policies.
> 7. **Logging:** Serilog with structured properties: `ThreadId`, `PatientId`, `CircuitState`, `AttemptNumber`, `SyncStatus`. Output to console sink only.
> 8. **Standards:** All code must be async/await throughout, thread-safe, and follow clean code conventions (meaningful names, single responsibility, no magic strings).

---

### 9b. Future — Phase 3: AWS Storage (swap in when ready)

> **Extend the Medical Sync Gateway with real AWS persistence:**
>
> 1. **DynamoDB implementation:** Create `DynamoDbSyncRepository` implementing the existing `ISyncRepository` interface. Use `AWSSDK.DynamoDBv2`. Write `SyncRecord` to `telemetry-records` table on success. Write failed records to `failed-packets` table in the fallback path.
> 2. **DI swap:** In `Program.cs`, replace `InMemorySyncRepository` registration with `DynamoDbSyncRepository`. No other code changes needed.
> 3. **Configuration:** Read AWS region and table names from `appsettings.json` / environment variables. No hardcoded strings.
> 4. **Infrastructure:** Provide `terraform/main.tf` provisioning both DynamoDB tables (`telemetry-records`, `failed-packets`) on Free Tier (5 RCU / 5 WCU) with `PAY_PER_REQUEST` as a variable toggle. Also provide `terraform/variables.tf` and `terraform/outputs.tf`.
> 5. **Logging:** Add AWS CloudWatch Logs as a second Serilog sink alongside console.

---

### 9c. Future — Phase 4: Testing & Hardening

> **Add tests and load verification to the Medical Sync Gateway:**
>
> 1. **Unit tests:** Test `TelemetryWorker` processing logic in isolation (mock `ISyncRepository` and `IEhrSyncService`). Test Polly retry and circuit breaker policies independently.
> 2. **Load test:** Write a script or test that fires 10,000+ `POST /telemetry` requests concurrently and verifies: channel does not drop records, all records appear in the repository (success + dead letter combined), no unhandled exceptions.
> 3. **Chaos test:** Force the mock EHR handler to return 100% failures. Verify: circuit opens after 5 failures, stays open for 30s, transitions to half-open, then closes on first success.
> 4. **Optional:** Add AWS Lambda as an edge ingestion layer that forwards payloads to the `/telemetry` endpoint.
