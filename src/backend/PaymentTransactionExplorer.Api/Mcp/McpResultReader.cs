using ModelContextProtocol.Protocol;

namespace PaymentTransactionExplorer.Api.Mcp;

/// <summary>Extracts text from an MCP tool result and surfaces protocol-level tool errors.</summary>
public static class McpResultReader
{
    /// <summary>Returns text content blocks joined by newlines or throws when the tool reports an error.</summary>
    public static string GetText(CallToolResult result)
    {
        if (result.IsError == true)
        {
            // Preserve the tool's diagnostic text for the caller instead of returning an empty,
            // success-shaped value when MCP marks the result as an error.
            var errorText = string.Join(
                Environment.NewLine,
                result.Content.OfType<TextContentBlock>().Select(block => block.Text));
            throw new InvalidOperationException($"MCP tool call failed: {errorText}");
        }

        return string.Join(
            Environment.NewLine,
            result.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }
}
