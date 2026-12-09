# YgzBank

[![build](https://github.com/yagizaydinli/YgzBank/actions/workflows/build.yml/badge.svg)](https://github.com/yagizaydinli/YgzBank/actions/workflows/build.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-336791)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-4-FF6600)

> 🇹🇷 Türkçe: [README.tr.md](README.tr.md)

A distributed **banking backend** built step by step with **.NET 10 microservices**, **PostgreSQL**, **RabbitMQ** and **Docker Compose**. The domain is customer onboarding in a bank: an application comes in, goes through a KYC (Know Your Customer) check, and becomes a customer record.

This is a learning and portfolio project. Each step adds one real need and the pattern that solves it, so the commit history reads as a sequence of design decisions. It is based on my 7+ years of work on banking, leasing and pension systems.

## Architecture (current state)

> **Where we are:** Phase 1 · Step 1.3 done. The KYC command goes to Compliance through a transactional outbox; Compliance sends the result back on a separate queue, and Onboarding updates the application status (`Submitted` → `KycPassed` / `KycRejected`). Duplicate results are ignored.
> Green = running · Grey dashed = planned

```mermaid
flowchart LR
  subgraph Clients
    RN[React Native<br/>customer app]
    WEB[React Web<br/>branch staff]
  end

  subgraph Edge
    MBFF[Mobile BFF<br/>rate limiting]
    BBFF[Branch BFF<br/>cookie session]
  end

  subgraph Services[Microservices]
    OB[Onboarding]
    CMP[Compliance<br/>KYC / AML]
    ACC[Account]
    CRM[Customer / CRM]
    NTF[Notification]
  end

  subgraph Infra[Infrastructure - docker compose]
    PG[(PostgreSQL)]
    RMQ[[RabbitMQ<br/>command queues]]
    K[[Kafka<br/>event stream]]
    R[(Redis)]
    KC[Keycloak]
  end

  RN --> MBFF
  WEB --> BBFF
  MBFF --> OB
  BBFF --> OB
  BBFF --> CRM
  MBFF --> KC
  BBFF --> KC
  MBFF --> R
  BBFF --> R
  OB -->|"KYC command: outbox → relay (kyc.check)"| RMQ -->|"compliance.kyc-check"| CMP
  CMP -->|"KYC result (kyc.completed)"| RMQ -->|"onboarding.kyc-result"| OB
  OB -->|events| K
  K --> ACC
  K --> CRM
  K --> NTF
  OB -->|onboarding DB| PG
  ACC --> PG
  CRM -->|customer DB| PG
  CRM ==>|"HTTP + timeout / retry / circuit breaker"| OB
  DEV([You: curl / .http]) -->|"HTTP :5101"| OB
  DEV -->|"HTTP :5102"| CRM
  MIG[/migrators<br/>one-off jobs/] -.->|schema| PG

  classDef running fill:#d7f0dd,stroke:#1f7a3f,color:#14211f;
  classDef planned fill:#f2f4f5,stroke:#9aa5a8,stroke-dasharray:4 3,color:#5b6b68;
  class PG,OB,CRM,CMP,RMQ,DEV,MIG running;
  class RN,WEB,MBFF,BBFF,ACC,NTF,K,R,KC planned;
```

## What is implemented

| Area | Details |
|---|---|
| **Microservices** | `Onboarding.Api` and `Customer.Api` (ASP.NET Core Minimal APIs), `Compliance.Worker` (background worker). Each service owns its database and DB user; services share no code, only HTTP/JSON or versioned message contracts (e.g. `kyc.check.v1`). |
| **Persistence** | EF Core 10 + Npgsql on PostgreSQL 17. Migrations run as separate one-off **migrator** jobs, not at application startup. |
| **Resilience** | Customer → Onboarding HTTP calls use `Microsoft.Extensions.Http.Resilience`: total timeout, retries and a circuit breaker. The "Customer 360" endpoint returns a partial response when Onboarding is down. |
| **Messaging** | RabbitMQ with the raw `RabbitMQ.Client` (no framework), quorum queues, least-privilege users (Onboarding can only publish, Compliance can only consume). Queues and exchanges are created by an init job, not by services. |
| **Transactional outbox** | The KYC command is saved in the same DB transaction as the application; a `BackgroundService` relay publishes it (`FOR UPDATE SKIP LOCKED`, batches, message id = outbox id). |
| **Idempotent consumer** | The KYC result handler uses a conditional `UPDATE` (`status = Submitted`), so redelivered messages do no harm. Compliance publishes the result before it acks the command. |
| **Health checks** | `/health/live` and `/health/ready` (database check) on every API. |
| **Security basics** | Secrets only in `.env` (git-ignored) or user secrets; ports bound to `127.0.0.1`; containers run as non-root; personal data (national ID, e-mail, phone) is never logged and is masked in responses. |
| **Developer experience** | One-command start with Docker Compose, VS Code debug profiles, `.http` request files. |

## Roadmap

| Phase | Topic | Status |
|---|---|---|
| 0 | Foundation: skeleton, Onboarding service, PostgreSQL, Customer service + service-to-service HTTP, resilience | ✅ Done |
| 1 | Messaging: RabbitMQ KYC command ✅, transactional outbox ✅, idempotent KYC result ✅, retry + dead-letter, Kafka events | 🟡 In progress |
| 2 | Redis: idempotency keys, cache-aside, OTP | ⚪ |
| 3 | Security: Keycloak, JWT, roles, resource-based authorization, PII | ⚪ |
| 4 | BFFs and rate limiting | ⚪ |
| 5 | Saga and end-to-end tracing (OpenTelemetry) | ⚪ |
| 6 | React web app (branch staff) | ⚪ |
| 7 | React Native app (customer) | ⚪ |

## Run it

Requirements: Docker Desktop (or Docker Engine with Compose).

```powershell
Copy-Item .env.example .env      # Linux/macOS: cp .env.example .env
# Edit .env and set your own passwords
docker compose up -d --build
docker compose ps
```

| Service | Address | Notes |
|---|---|---|
| Onboarding | http://127.0.0.1:5101 | `POST /api/v1/applications`, `GET /api/v1/applications/{id}`, `POST /api/v1/applications/search`. Examples: [Onboarding.http](src/Onboarding/Onboarding.Api/Onboarding.http) |
| Customer | http://127.0.0.1:5102 | `POST /api/v1/customers`, `GET /api/v1/customers/{id}`, `GET /api/v1/customers/{id}/overview`. Examples: [Customer.http](src/Customer/Customer.Api/Customer.http) |
| Compliance | (no port) | Background worker. Scale it with `docker compose up -d --scale compliance=2` |
| RabbitMQ UI | http://127.0.0.1:15672 | Admin user and password from `.env` |
| PostgreSQL | 127.0.0.1:5432 | Admin and service passwords from `.env` |

Startup order:

```
postgres (healthy) → postgres-init (DBs and users) ─┬→ onboarding-migrator ─┐
                                                    └→ customer-migrator   → customer
rabbitmq (healthy) → rabbitmq-init (vhost, exchanges, queues, users) ─┬────┴→ onboarding
                                                                      └→ compliance
```

`docker compose down` stops everything; `docker compose down -v` also deletes all database data.

## Project structure

```
src/
  Onboarding/Onboarding.Api      applications, outbox relay, KYC result consumer
  Customer/Customer.Api          customers, Customer 360 with resilient HTTP client
  Compliance/Compliance.Worker   KYC check worker
infra/                           PostgreSQL and RabbitMQ init scripts
docs/                            learning guide and debug guide (Turkish)
```

## A note on language

Code identifiers are in English. Code comments and the step-by-step learning guide ([docs/OGRENME_REHBERI.md](docs/OGRENME_REHBERI.md)) are in Turkish, because I wrote them as my own learning notes: every line explains what it does and why.

## Author

**Yağız Aydınlı** — Full-Stack .NET Developer, Budapest
[LinkedIn](https://www.linkedin.com/in/yagizaydinli/) · [novayag.com](https://novayag.com)
