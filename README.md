# Payment Transaction Explorer

A locally runnable full-stack demo for exploring **fictional payment transactions** with natural-language questions. The Angular UI sends a question to an ASP.NET Core API. Gemini converts it to a structured intent; the application validates that intent and queries a locally seeded SQLite database. The same read-only transaction operations are available through REST and MCP tools.

This is a synthetic-data demo, not a connection to S&P Global or any other company, payment system, tax authority, or production dataset. It provides operational reporting examples, not tax, accounting, or legal advice. Do not load company or customer data into the demo or send it to an external AI provider without approval.

## What you can explore

The seeded data represents payment transactions, refunds, and adjustments with transaction dates, types and subtypes, tax jurisdictions and types, tax periods, currencies, gross/tax/net amounts, statuses, settlement dates, and synthetic references.

Example questions:

- “Show completed payments by tax jurisdiction for the last 30 days.”
- “What is the total gross amount for withholding transactions in US-CA this quarter?”
- “Compare transaction counts by transaction type and status over the last 14 days.”
- “Show pending VAT remittances in GBP.”
- “List failed transactions above 10,000 USD.”
- “How much tax amount was recorded by tax type last month?”
- “Show refund transactions by jurisdiction for the last 90 days.”
- “What transaction types, statuses, currencies, and jurisdictions can I query?”

The query requires one currency at a time to avoid adding unlike currencies together. Amounts are positive magnitudes; refunds and adjustments are not automatically netted against payments. Ask for the relevant transaction types separately when comparing them. The backend validates supported fields, filters, aggregation, date range, and result limit before querying. Queries are read-only and do not initiate, modify, settle, or reverse payments.

## Architecture

```text
Angular UI (localhost:4200)
    │ POST /api/ask
    ▼
ASP.NET Core API + MCP server (localhost:5080)
    ├── AskService
    │     ├── Gemini: natural language → structured intent
    │     └── PaymentQueryValidator → shared payment operations
    ├── REST controllers ─────────┐
    ├── MCP tools ────────────────┴── shared in-process payment operations
    └── SQLite repositories (synthetic transaction and tool-usage data)
```

The REST API and MCP server run in one ASP.NET Core process in this demo. Both call the same application operations directly; the API does not make an HTTP call to its own MCP endpoint. An external MCP client can still connect through `/mcp`. This keeps the demo simple while preserving a boundary that can later be hosted independently.

## Requirements

- .NET 10 SDK
- Node.js and npm
- Internet access and a Gemini API key to use natural-language questions

SQLite is embedded; no separate database server is required. The dimensions, structured query endpoint, and MCP transaction tools do not require Gemini.

## Run locally

Run these commands from the repository root.

1. Configure the Gemini key with .NET user-secrets:

   ```powershell
   dotnet user-secrets init --project .\src\backend\PaymentTransactionExplorer.Api
   dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project .\src\backend\PaymentTransactionExplorer.Api
   ```

   Alternatively, set `GEMINI_API_KEY` in the current PowerShell session.

2. Start the backend:

   ```powershell
   dotnet run --project .\src\backend\PaymentTransactionExplorer.Api
   ```

3. In a second terminal, start the Angular UI:

   ```powershell
   cd .\src\frontend\payment-transaction-explorer-ui
   npm install
   npm start
   ```

4. Open `http://localhost:4200/`.

The Angular development server proxies API requests to `http://localhost:5080`. On first startup, the backend creates and seeds `Data/payment-transactions.db` under its application output directory. Existing database files are not deleted or overwritten by changing the configured database path.

The Gemini key is used only by the backend and is never needed in Angular. Before using an external AI service from a company device, follow your organization's AI and data-handling policies. Only the user's question and the dimensions needed for interpretation are sent to Gemini; transaction records remain in the local database.

## REST API

| Method and route | Purpose |
|---|---|
| `GET /` | Service and endpoint information |
| `GET /api/health` | Health check |
| `GET /api/tools` | MCP tool names and descriptions |
| `GET /api/transactions/dimensions` | Supported filter values and query fields |
| `POST /api/transactions/query` | Read-only structured transaction query; no Gemini call |
| `POST /api/ask` | Interpret a natural-language question and query transactions |
| `GET /api/usage` | Successful tool usage in the rolling 30-day window |
| `/mcp` | MCP Streamable HTTP endpoint |

Structured query example:

```powershell
$query = @{
  startDate = (Get-Date).AddDays(-29).ToString("yyyy-MM-dd")
  endDate = (Get-Date).ToString("yyyy-MM-dd")
  transactionType = "Payment"
  status = "Completed"
  currency = "USD"
  groupBy = "TaxJurisdiction"
  amountField = "GrossAmount"
  aggregation = "Sum"
  limit = 20
} | ConvertTo-Json

Invoke-RestMethod `
  -Method Post `
  -Uri http://localhost:5080/api/transactions/query `
  -ContentType "application/json" `
  -Body $query
```

The structured query accepts optional filters for `transactionType`, `transactionSubType`, `taxJurisdiction`, `taxType`, `status`, currency, and gross-amount bounds. `groupBy` supports `None` and the fields returned by the dimensions endpoint. Amount fields are `GrossAmount`, `TaxAmount`, `NetAmount`, and `TransactionCount`; aggregations are `Sum`, `Average`, and `Count`. The default date range is the most recent 30 days, and the maximum supported range is 365 days. Results include grouped totals and a capped list of matching transaction details.

The ask response includes the interpreted intent, summary, query result or dimensions, tool names called, assumptions, and `isSimulatedData: true`. Usage reports successful calls by tool; a fresh local database starts at zero.

## MCP tools

- `list_transaction_dimensions` discovers supported transaction types, subtypes, jurisdictions, tax types, statuses, currencies, and query fields.
- `query_payment_transactions` performs a validated, read-only search with optional grouping and financial aggregates.

Gemini proposes a structured intent; it does not generate SQL. The backend validates the intent and query against supported dimensions and constraints before passing it to the shared payment operations. SQL values are parameterized and dynamic grouping is restricted to an allowlist.

An MCP-compatible client can connect to `http://localhost:5080/mcp` using Streamable HTTP. The same tools can be discovered from `GET /api/tools`.

## Demo boundary

- All transaction data is deterministic, fictional, and seeded locally.
- References and identifiers are synthetic; no production payment data is included.
- This is a read-only exploration workflow. It does not execute payments or provide tax advice.
- Totals are limited to one currency per query. Refunds and adjustments are represented as positive magnitudes and are not netted automatically.
- Tool usage is local demo telemetry, not a production adoption or performance measurement.
- A production integration would need approved data access, identity and authorization, audit controls, operational monitoring, and an organization-approved AI/data-handling design before replacing the synthetic repository.
