using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PaymentTransactionExplorer.Api.Application;
using PaymentTransactionExplorer.Api.Models;

namespace PaymentTransactionExplorer.Api.Services;

/// <summary>
/// Gemini-backed adapter that translates a user question into the application's structured intent.
/// </summary>
/// <remarks>
/// The model is used only for classification and filter extraction. Application validation and
/// parameterized repository queries remain responsible for deciding what data can be returned.
/// </remarks>
public sealed class GeminiClient(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<GeminiClient> logger) : IIntentInterpreter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<PaymentTransactionIntent> InterpretAsync(
        string question,
        TransactionDimensions dimensions,
        CancellationToken cancellationToken)
    {
        // Prefer normal .NET configuration/user-secrets, with the environment variable as a
        // convenient deployment fallback. The key is sent only in the provider request header.
        var apiKey = configuration["Gemini:ApiKey"] ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new IntentProviderException(
                IntentProviderFailure.NotConfigured,
                "Gemini is not configured. Set Gemini:ApiKey using .NET user-secrets or GEMINI_API_KEY.");
        }

        var model = configuration["Gemini:Model"] ?? "gemini-2.5-flash";
        var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        // Keep model guidance explicit about data and financial semantics, and provide live
        // dimensions so it can select only values this demo actually supports.
        var prompt = $$"""
            Interpret the user's question about payment transaction records and return one JSON object
            matching the schema. You classify and filter only; never calculate totals or invent records.
            Use only dimension values from the provided lists. Use intent "list_dimensions" for questions
            about available fields/values, "query_transactions" for transaction searches or summaries,
            and "unsupported" for unrelated questions.

            Supported examples:
            - "completed tax payments for the UK last month": transactionType=Payment, status=Completed,
              jurisdiction=GB, date range for last month.
            - "total gross amount by transaction subtype for Q4": amountField=GrossAmount,
              aggregation=Sum, groupBy=TransactionSubType, select the most recent complete Q4 if year omitted.
            - "failed transactions above 50000 USD": status=Failed, currency=USD, minGrossAmount=50000.
            - "compare refunds and payments by jurisdiction this year": do not net payment/refund amounts;
              leave transactionType blank and group by TaxJurisdiction,TransactionType.
            - "pending VAT remittances for 2025-Q4": status=Pending, taxType=VAT,
              transactionSubType=TaxRemittance, and use that tax period's calendar dates.
            - "how many records": aggregation=Count and amountField=TransactionCount.

            For unspecified dates, leave startDate and endDate blank and set rangeDays=30.
            For explicit ranges, supply both startDate and endDate as YYYY-MM-DD. Maximum range is 365 days.
            Default currency to USD unless the user names another supported currency. Never aggregate
            different currencies; this system filters to one currency. Default groupBy=TaxJurisdiction,
            amountField=GrossAmount, aggregation=Sum, and limit=20.
            Amounts are positive magnitudes. Do not infer net cash flow from refunds.
            Optional string filters should be empty when unspecified. Optional amount bounds should be null.

            Supported dimensions:
            {{JsonSerializer.Serialize(dimensions, JsonOptions)}}

            User question:
            {{question}}
            """;

        // Constrain the provider response to the same fields consumed by PaymentTransactionIntent.
        // Schema-constrained JSON reduces parsing ambiguity but does not replace server-side validation.
        var payload = new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = prompt } }
                }
            },
            generationConfig = new
            {
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        intent = new { type = "STRING", @enum = new[] { "list_dimensions", "query_transactions", "unsupported" } },
                        transactionType = new { type = "STRING" },
                        transactionSubType = new { type = "STRING" },
                        taxJurisdiction = new { type = "STRING" },
                        taxType = new { type = "STRING" },
                        status = new { type = "STRING" },
                        currency = new { type = "STRING" },
                        startDate = new { type = "STRING" },
                        endDate = new { type = "STRING" },
                        rangeDays = new { type = "INTEGER" },
                        groupBy = new { type = "STRING" },
                        amountField = new { type = "STRING" },
                        aggregation = new { type = "STRING" },
                        minGrossAmount = new { type = "NUMBER", nullable = true },
                        maxGrossAmount = new { type = "NUMBER", nullable = true },
                        limit = new { type = "INTEGER" }
                    },
                    required = new[]
                    {
                        "intent", "transactionType", "transactionSubType", "taxJurisdiction",
                        "taxType", "status", "currency", "startDate", "endDate", "rangeDays",
                        "groupBy", "amountField", "aggregation", "minGrossAmount",
                        "maxGrossAmount", "limit"
                    }
                }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("x-goog-api-key", apiKey);

        HttpResponseMessage response;
        try
        {
            // HttpClient is supplied by the factory and has a configured timeout; also pass the
            // caller's token so a disconnected request can cancel provider work.
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Could not reach the Gemini provider.");
            throw new IntentProviderException(IntentProviderFailure.Unavailable, "The intent provider could not be reached.");
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The Gemini provider request timed out.");
            throw new IntentProviderException(IntentProviderFailure.Unavailable, "The intent provider request timed out.");
        }

        using (response)
        {
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                // Preserve rate-limit information for the controller while keeping provider
                // response bodies (which may contain sensitive diagnostics) out of client errors.
                var failure = response.StatusCode == HttpStatusCode.TooManyRequests
                    ? IntentProviderFailure.RateLimited
                    : IntentProviderFailure.Unavailable;
                logger.LogWarning("Gemini provider returned HTTP {StatusCode}.", (int)response.StatusCode);
                throw new IntentProviderException(failure, "The intent provider could not complete the request.");
            }

            try
            {
                // Gemini wraps generated JSON inside its candidates/content/parts envelope.
                // Validate each layer before deserializing the application intent.
                using var document = JsonDocument.Parse(responseBody);
                if (!document.RootElement.TryGetProperty("candidates", out var candidates) ||
                    candidates.ValueKind != JsonValueKind.Array ||
                    candidates.GetArrayLength() == 0 ||
                    !candidates[0].TryGetProperty("content", out var content) ||
                    !content.TryGetProperty("parts", out var parts) ||
                    parts.ValueKind != JsonValueKind.Array ||
                    parts.GetArrayLength() == 0 ||
                    !parts[0].TryGetProperty("text", out var textElement) ||
                    textElement.ValueKind != JsonValueKind.String)
                {
                    throw new JsonException("Gemini did not return a structured text candidate.");
                }

                var text = textElement.GetString();
                if (string.IsNullOrWhiteSpace(text))
                {
                    throw new JsonException("Gemini returned an empty interpretation.");
                }

                return JsonSerializer.Deserialize<PaymentTransactionIntent>(text, JsonOptions)
                    ?? throw new JsonException("Gemini returned an empty interpretation.");
            }
            catch (JsonException exception)
            {
                // Keep malformed-provider-response classification separate from transport failures.
                logger.LogWarning(exception, "Gemini returned an invalid structured response.");
                throw new IntentProviderException(
                    IntentProviderFailure.InvalidResponse,
                    "The intent provider returned an invalid response.",
                    exception);
            }
        }
    }
}
