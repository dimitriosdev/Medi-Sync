# MediSync — Resilient Medical Sync Gateway

A high-performance backend engine built in **C# / .NET 8** demonstrating distributed systems patterns: Producer-Consumer with bounded channels, multi-threaded parallel processing, and full resilience via Polly — backed by AWS DynamoDB and provisioned with Terraform.

---

## Architecture

```
POST /telemetry
      │
      ▼ 202 Accepted (non-blocking)
┌─────────────────────┐
│   Minimal API       │  Writes to bounded Channel<PatientTelemetry>
│   (Producer)        │  Capacity: 10,000 | FullMode: Wait
└──────────┬──────────┘
           │
           ▼
┌─────────────────────┐
│  TelemetryWorker    │  BackgroundService
│  (Consumer)         │  Parallel.ForEachAsync — MaxDegreeOfParallelism: 10
└──────────┬──────────┘
           │
           ▼ Polly AsyncPolicyWrap
┌─────────────────────┐     ┌──────────────────────┐
│  Fallback           │────►│  Remote EHR API       │
│  Circuit Breaker    │     │  (mock: 30% failures) │
│  Retry (3x exp.)    │     └──────────────────────┘
└──────────┬──────────┘
           │ on failure
           ▼
┌─────────────────────┐
│  ISyncRepository    │  InMemory (dev) or DynamoDB (prod)
│  telemetry-records  │  Successful syncs
│  failed-packets     │  Dead-lettered records
└─────────────────────┘
```

---

## Tech Stack

| Concern        | Technology                                    |
|----------------|-----------------------------------------------|
| Runtime        | C# / .NET 8                                   |
| Architecture   | Producer-Consumer (`System.Threading.Channels`) |
| Concurrency    | `Parallel.ForEachAsync` (parallelism: 10)     |
| Resilience     | Polly 7 — Retry + Circuit Breaker + Fallback  |
| Logging        | Serilog (console + optional CloudWatch)       |
| Storage        | AWS DynamoDB (pluggable via `ISyncRepository`) |
| Infrastructure | Terraform (IaC)                               |

---

## Project Structure

```
MediSync/
├── MediSync.Api/            # Entry point — Minimal API, DI, Serilog, channel
├── MediSync.Worker/         # BackgroundService, EhrSyncService, Polly policies
├── MediSync.Infrastructure/ # Models, ISyncRepository, InMemory + DynamoDB impls
├── MediSync.Tests/          # xUnit test project (Phase 4)
├── terraform/               # DynamoDB tables + IAM policy
├── docs/Project_Brief.md    # Full spec and implementation plan
└── global.json              # Pins SDK to .NET 8
```

---

## Getting Started

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- AWS credentials configured (`aws configure` or environment variables)
- [Terraform](https://developer.hashicorp.com/terraform/install) — for infrastructure provisioning

### 1. Provision AWS infrastructure

```bash
cd terraform
terraform init
terraform plan
terraform apply
```

This creates two DynamoDB tables (`telemetry-records`, `failed-packets`) at **5 RCU / 5 WCU** — within the AWS permanent free tier ($0).

After apply, attach the IAM policy to your user:
```bash
aws iam attach-user-policy \
  --user-name <your-iam-user> \
  --policy-arn $(terraform output -raw iam_policy_arn)
```

### 2. Configure

In `MediSync.Api/appsettings.json`, set:
```json
"Storage": { "UseDynamoDB": true }
```

To run with in-memory storage (no AWS required):
```json
"Storage": { "UseDynamoDB": false }
```

### 3. Run

```bash
dotnet run --project MediSync.Api
```

### 4. Send telemetry

```bash
curl -X POST https://localhost:7199/telemetry \
  -H "Content-Type: application/json" \
  -d '{"patientId":"P-001","heartRate":78,"oxygenLevel":98.5,"timestamp":"2026-03-11T10:00:00Z"}'
```

Or use the included `MediSync.Api/MediSync.Api.http` file in VS Code / Rider / Visual Studio.

---

## Resilience Behaviour

| Event | Behaviour |
|-------|-----------|
| Transient HTTP failure | Retry up to 3 times with exponential backoff: 2s → 4s → 8s |
| 5 consecutive failures | Circuit opens — fast-fails for 30 seconds |
| Circuit open | Record dead-lettered to `failed-packets` table, logged as `[FALLBACK]` |
| 30s elapsed | Circuit moves to half-open, tests with next request |
| Success | Circuit closes — `[CIRCUIT] HALF-OPEN → CLOSED` logged |

The `RandomFailureHandler` simulates ~30% HTTP failure rate in all environments to exercise these policies continuously.

---

## CloudWatch Logging (optional)

Disabled by default. Enable in `appsettings.json`:
```json
"Logging": { "EnableCloudWatch": true }
```

> **Cost note:** CloudWatch Logs are free for the first 12 months (5 GB/month), then $0.50/GB. Keep disabled for local development.

---

## Roadmap

- [x] Phase 1 — Core pipeline (Channel, BackgroundService, Serilog)
- [x] Phase 2 — Resilience (Polly Retry + Circuit Breaker + Fallback)
- [x] Phase 3 — AWS DynamoDB persistence + Terraform IaC
- [ ] Phase 4 — Unit tests, load simulation, chaos testing
