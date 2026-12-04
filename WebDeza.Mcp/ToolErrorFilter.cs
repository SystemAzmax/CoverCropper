using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace WebDeza.Mcp;

/// <summary>
/// ツールのエラーを、理由の日本語の文だけにして返すフィルター（設計書 F-14 の「エラー」）。
/// SDK は McpException の文の前に「An error occurred invoking '…': 」を付け、標準エラー出力にスタックトレースを書くので、
/// その手前で McpException を受け取り、文だけのエラーの結果（isError）にする
/// </summary>
public static class ToolErrorFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Create(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        ArgumentNullException.ThrowIfNull(next);
        return async (context, cancellationToken) =>
        {
            try
            {
                return await next(context, cancellationToken).ConfigureAwait(false);
            }
            catch (McpException ex)
            {
                // 引数の誤りはサーバーの問題ではないので書かない。思いがけない例外（ImageStore.RunAsync が包んだもの）は、
                // 警告として標準エラー出力に書く
                if (ex.InnerException is { } inner)
                {
                    context.Services?.GetService<ILoggerFactory>()?.CreateLogger(typeof(ToolErrorFilter))
                        .LogWarning(inner, "Tool {Tool} failed: {Message}", context.Params?.Name, ex.Message);
                }
                return Failure(ex.Message);
            }
        };
    }

    /// <summary>理由の文だけのエラーの結果</summary>
    public static CallToolResult Failure(string message)
        => new() { IsError = true, Content = [new TextContentBlock { Text = message }] };
}
