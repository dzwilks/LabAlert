# LabAlert Client

The LabAlert client is a React 19 single-page web application built with Vite. It displays unacknowledged abnormal and critical lab results from the LabAlert API, lets users filter by patient name/ID and patient unit, and supports acknowledging individual results.

> **Not for clinical use as-is.** This prototype has no authentication, authorization, user identity, or audit trail, and is not a substitute for a clinical notification system.

## Prerequisites

- **Node.js** (a version supported by Vite 8) and **npm**
- **LabAlert Server** running locally at `http://127.0.0.1:5000` (see [`../server/readme.md`](../server/readme.md))

## Install Dependencies

From the `client` directory:

```sh
npm ci
```

(`npm install` also works if you are updating dependencies.)

## Run in Local Development

1. Ensure the LabAlert server is running on `http://127.0.0.1:5000` with its SQL Server/Azure SQL database initialized.
2. Start the Vite development server from the `client` directory:

   ```sh
   npm run dev
   ```

3. Open the local URL printed in the terminal (by default `http://localhost:5173`).

### How API Proxying Works

`vite.config.js` configures the dev server to proxy `/api` requests to `http://127.0.0.1:5000`:

- `GET /api/results?patient=...&unit=...` — fetches unacknowledged abnormal and critical results
- `POST /api/results/{id}/acknowledge` — marks a result as acknowledged

The UI fetches results on page load, when filter inputs change, and after an acknowledgement. Refresh the browser page to fetch newly ingested HL7 results.

## Available Scripts

| Script | Command | Description |
| --- | --- | --- |
| Dev server | `npm run dev` | Starts Vite with hot reload and `/api` proxy |
| Build | `npm run build` | Outputs production static assets to `dist/` |
| Lint | `npm run lint` | Runs `oxlint` with `.oxlintrc.json` |
| Preview | `npm run preview` | Serves `dist/` locally for inspection |

> **Note on `npm run preview`:** `vite.config.js` defines `server.proxy` for `npm run dev`, not `preview.proxy`. During `npm run preview`, `/api` calls will not be forwarded to the backend unless you serve the app behind a reverse proxy or add `preview.proxy` in `vite.config.js`.

## Build and Local Deployment

To create a production bundle locally:

```sh
npm run build
```

This generates static assets in `client/dist/`. To deploy locally or in a hosted environment:

1. Serve the contents of `client/dist/` from a static file server or reverse proxy (such as Nginx, Caddy, IIS, or YARP).
2. Route `/api/*` requests from the same origin to the running LabAlert .NET server (for example, `http://127.0.0.1:5000`) so browser requests to `/api/...` reach the backend without CORS configuration.
