# LabAlert Server

The LabAlert server (`LabAlert.Api`) is an ASP.NET Core (.NET 10) service that exposes an HTTP API for viewing and acknowledging flagged lab results and hosts a background TCP MLLP listener (`MllpListener`) to ingest HL7 v2 `ORU^R01` messages into SQL Server or Azure SQL.

> **Not for clinical use as-is.** There is no authentication, authorization, clinician identity or audit trail, transport encryption (MLLP is plain TCP), message deduplication, or handling of corrected/cancelled results. Protect the API, database, and MLLP endpoint before using real patient data.

## Prerequisites

- **.NET 10 SDK** (`net10.0`)
- **Docker Desktop** (runs the local SQL Server container and initializes the database schema)

## Start the Database with Docker Compose

The repository includes [`../docker-compose.yml`](../docker-compose.yml), which starts SQL Server 2022 on `127.0.0.1:1433`, creates the `LabAlert` database, and applies [`schema.sql`](schema.sql) automatically on first startup.

From the repository root:

```sh
docker compose up -d
```

(Or from the `server` directory: `docker compose -f ../docker-compose.yml up -d`.)

Wait for the `db-init` container to finish initializing the schema (`docker compose ps` will show `sqlserver` as `healthy` and `db-init` as `Exited (0)`).

Useful Docker Compose commands (run from the repository root):

- View initialization logs: `docker compose logs db-init`
- Stop the database container: `docker compose down`
- Stop and delete the persisted database volume: `docker compose down -v`

By default, `docker-compose.yml` uses the local development `sa` password `LabAlert_Dev!123` (override by setting `MSSQL_SA_PASSWORD` before running `docker compose up -d`).

## Configuration

Configuration is read via standard ASP.NET Core configuration providers (`appsettings.json` and environment variables):

| Setting | Environment Variable | Required | Default | Description |
| --- | --- | --- | --- | --- |
| `ConnectionStrings:LabAlert` | `ConnectionStrings__LabAlert` | Yes | — | SQL Server / Azure SQL connection string |
| `Mllp:Address` | `Mllp__Address` | No | `127.0.0.1` | Literal IP address for the MLLP TCP listener |
| `Mllp:Port` | `Mllp__Port` | No | `2575` | TCP port for the MLLP listener |

Do not commit credentials into `appsettings.json`. Supply `ConnectionStrings__LabAlert` through environment variables (or .NET User Secrets for local development).

## Run in Local Development

Pass `--urls http://127.0.0.1:5000` so the HTTP API listens on port `5000`, matching the `/api` proxy target configured in `client/vite.config.js`.

### PowerShell (Windows)

```powershell
$env:ConnectionStrings__LabAlert = "Server=127.0.0.1,1433;Database=LabAlert;User Id=sa;Password=LabAlert_Dev!123;TrustServerCertificate=True;"
dotnet run --project LabAlert.Api.csproj --urls http://127.0.0.1:5000
```

### Bash / sh

```sh
export ConnectionStrings__LabAlert='Server=127.0.0.1,1433;Database=LabAlert;User Id=sa;Password=LabAlert_Dev!123;TrustServerCertificate=True;'
dotnet run --project LabAlert.Api.csproj --urls http://127.0.0.1:5000
```

Once started:

- **HTTP API** listens on `http://127.0.0.1:5000`
- **MLLP TCP listener** listens on `127.0.0.1:2575` (unless overridden via `Mllp__Address` / `Mllp__Port`)

### Optional: Build and Verify

```sh
dotnet build LabAlert.Api.csproj
```

## Endpoints and MLLP Behavior

### HTTP API (`Program.cs`)

- `GET /api/results?patient=<text>&unit=<text>` — Returns unacknowledged `Critical` and `Abnormal` results (`Severity <> 'Normal' AND AcknowledgedAt IS NULL`), sorted with `Critical` first, then newest first.
- `POST /api/results/{id}/acknowledge` — Sets `AcknowledgedAt` on an unacknowledged abnormal/critical result and returns `204 No Content` (or `404 Not Found` if missing or already acknowledged).

### MLLP Listener (`MllpListener.cs`, `Hl7Results.cs`)

- Accepts plain TCP connections with UTF-8 HL7 v2 `ORU^R01` messages framed with `VT` (`0x0B`), payload (max 1 MiB), and `FS CR` (`0x1C 0x0D`).
- Parses `PID-3`/`5`, `PV1-3.1`, `OBR-2`/`3`/`4`, and `OBX-3`/`5`/`6`/`7`/`8`.
- Inserts all parsed results in a single SQL transaction and replies with an MLLP-framed `AA` acknowledgement on commit, or `AE` on parse/database failure when a valid `MSH` is present.

## Local Publish and Deployment

To publish a Release build locally:

```sh
dotnet publish LabAlert.Api.csproj -c Release -o ./publish
```

Run the published service with the required environment variables set:

```powershell
$env:ConnectionStrings__LabAlert = "<your SQL Server connection string>"
dotnet ./publish/LabAlert.Api.dll --urls http://127.0.0.1:5000
```

For a full local or production-style deployment alongside the frontend, run the published server behind a reverse proxy that serves `../client/dist` and forwards `/api` traffic to the backend URL, while restricting network access to the MLLP TCP port.
