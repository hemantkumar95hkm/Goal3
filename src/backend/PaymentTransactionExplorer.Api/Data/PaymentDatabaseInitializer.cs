using System.Globalization;
using Microsoft.Data.Sqlite;

namespace PaymentTransactionExplorer.Api.Data;

/// <summary>Creates the local SQLite schema and seeds deterministic fictional transaction data.</summary>
public sealed class PaymentDatabaseInitializer(
    SqliteConnectionFactory connectionFactory,
    TimeProvider timeProvider)
{
    private static readonly string[] TransactionTypes = ["Payment", "Refund", "Adjustment"];
    private static readonly string[] PaymentSubTypes =
        ["TaxRemittance", "Withholding", "EstimatedPayment", "Penalty"];
    private static readonly string[] Jurisdictions =
        ["US-CA", "US-NY", "US-TX", "GB", "IN", "DE", "CA", "AU"];
    private static readonly string[] TaxTypes =
        ["VAT", "SalesTax", "CorporateIncomeTax", "PayrollWithholding", "ExciseTax"];
    private static readonly string[] Statuses = ["Completed", "Pending", "Failed", "Reversed"];

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var schema = connection.CreateCommand();
        // Keep schema setup idempotent so each application start can safely prepare a new or existing
        // demo database without dropping user data.
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS PaymentTransactions (
                TransactionId TEXT PRIMARY KEY,
                TransactionDate TEXT NOT NULL,
                TransactionType TEXT NOT NULL,
                TransactionSubType TEXT NOT NULL,
                TaxJurisdiction TEXT NOT NULL,
                TaxType TEXT NOT NULL,
                TaxPeriod TEXT NOT NULL,
                Currency TEXT NOT NULL,
                GrossAmountCents INTEGER NOT NULL,
                TaxAmountCents INTEGER NOT NULL,
                NetAmountCents INTEGER NOT NULL,
                Status TEXT NOT NULL,
                SettlementDate TEXT,
                Reference TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_PaymentTransactions_Date
                ON PaymentTransactions (TransactionDate);
            CREATE INDEX IF NOT EXISTS IX_PaymentTransactions_Filters
                ON PaymentTransactions (Currency, Status, TaxJurisdiction, TransactionType);
            CREATE TABLE IF NOT EXISTS ToolUsage (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ToolName TEXT NOT NULL,
                EntityKey TEXT,
                Succeeded INTEGER NOT NULL,
                DurationMs INTEGER NOT NULL,
                CalledAt TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_ToolUsage_CalledAt
                ON ToolUsage (CalledAt);
            """;
        await schema.ExecuteNonQueryAsync(cancellationToken);

        await using var countCommand = connection.CreateCommand();
        countCommand.CommandText = "SELECT COUNT(*) FROM PaymentTransactions;";
        if (Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture) == 0)
        {
            // Seed only an empty transaction table; an existing dataset is never replaced on startup.
            await SeedAsync(connection, cancellationToken);
        }
    }

    /// <summary>
    /// Inserts a repeatable sample dataset in one transaction so startup cannot leave a partial seed.
    /// </summary>
    private async Task SeedAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = (SqliteTransaction)transaction;
        // Parameterize the seed insert and reuse the command for each row.
        command.CommandText = """
            INSERT INTO PaymentTransactions (
                TransactionId, TransactionDate, TransactionType, TransactionSubType,
                TaxJurisdiction, TaxType, TaxPeriod, Currency, GrossAmountCents,
                TaxAmountCents, NetAmountCents, Status, SettlementDate, Reference)
            VALUES (
                @id, @date, @type, @subType, @jurisdiction, @taxType, @period, @currency,
                @gross, @tax, @net, @status, @settlement, @reference);
            """;

        var id = command.Parameters.Add("@id", SqliteType.Text);
        var date = command.Parameters.Add("@date", SqliteType.Text);
        var type = command.Parameters.Add("@type", SqliteType.Text);
        var subType = command.Parameters.Add("@subType", SqliteType.Text);
        var jurisdiction = command.Parameters.Add("@jurisdiction", SqliteType.Text);
        var taxType = command.Parameters.Add("@taxType", SqliteType.Text);
        var period = command.Parameters.Add("@period", SqliteType.Text);
        var currency = command.Parameters.Add("@currency", SqliteType.Text);
        var gross = command.Parameters.Add("@gross", SqliteType.Integer);
        var tax = command.Parameters.Add("@tax", SqliteType.Integer);
        var net = command.Parameters.Add("@net", SqliteType.Integer);
        var status = command.Parameters.Add("@status", SqliteType.Text);
        var settlement = command.Parameters.Add("@settlement", SqliteType.Text);
        var reference = command.Parameters.Add("@reference", SqliteType.Text);

        var today = timeProvider.GetUtcNow().UtcDateTime.Date;
        for (var index = 0; index < 240; index++)
        {
            // The seed varies by row but remains reproducible between fresh database runs.
            var random = new Random(91_007 + index);
            var transactionDate = today.AddDays(-index * 2);
            var selectedType = TransactionTypes[index % TransactionTypes.Length];
            // Keep subtype choices consistent with their parent transaction type.
            var selectedSubType = selectedType switch
            {
                "Refund" => "Refund",
                "Adjustment" => "Correction",
                _ => PaymentSubTypes[(index / 12) % PaymentSubTypes.Length]
            };
            var selectedJurisdiction = Jurisdictions[index % Jurisdictions.Length];
            var selectedStatus = index % 17 == 0
                ? "Failed"
                : index % 13 == 0
                    ? "Pending"
                    : index % 19 == 0 ? "Reversed" : "Completed";
            // Amounts are generated and stored as integer cents; tax is a fictional fraction
            // of gross amount, and net is derived for internal consistency.
            var grossCents = random.Next(2_500, 7_500_001);
            var taxCents = (long)Math.Round(grossCents * (random.Next(5, 260) / 1_000m), MidpointRounding.AwayFromZero);

            id.Value = $"DEMO-TX-{index + 1:0000}";
            date.Value = transactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            type.Value = selectedType;
            subType.Value = selectedSubType;
            jurisdiction.Value = selectedJurisdiction;
            taxType.Value = TaxTypes[index % TaxTypes.Length];
            period.Value = $"{transactionDate.Year}-Q{((transactionDate.Month - 1) / 3) + 1}";
            currency.Value = CurrencyFor(selectedJurisdiction);
            gross.Value = grossCents;
            tax.Value = taxCents;
            net.Value = grossCents - taxCents;
            status.Value = selectedStatus;
            settlement.Value = selectedStatus is "Completed" or "Reversed"
                ? transactionDate.AddDays(random.Next(1, 6)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : DBNull.Value;
            reference.Value = $"SAMPLE-REF-{index + 1:000000}";
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Assigns a plausible demo currency based on the transaction jurisdiction.</summary>
    private static string CurrencyFor(string jurisdiction) => jurisdiction switch
    {
        "GB" => "GBP",
        "IN" => "INR",
        "DE" => "EUR",
        "CA" => "CAD",
        "AU" => "AUD",
        _ => "USD"
    };
}
