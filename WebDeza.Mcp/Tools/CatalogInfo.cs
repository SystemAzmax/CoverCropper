using System.Text.Json;
using ModelContextProtocol;
using WebDeza.Imaging.Filters;
using WebDeza.Imaging.Formats;
using WebDeza.Imaging.Parameters;

namespace WebDeza.Mcp.Tools;

/// <summary>形式 1 つ（list_formats の結果。設計書 F-14）</summary>
/// <param name="Id">形式の ID（save_image などで指定する）</param>
/// <param name="Name">表示名</param>
/// <param name="Extensions">拡張子（先頭が保存するときの拡張子）</param>
/// <param name="CanOpen">開ける</param>
/// <param name="CanSave">保存できる</param>
/// <param name="KeepsTransparency">透過を保てる（保てない形式は、背景色で塗って保存する）</param>
/// <param name="SizeTuningOption">ファイルサイズの上限を指定したときに調整するオプションのキー。上限を使えない形式は null</param>
/// <param name="Requirement">読み書きに要る OS の拡張機能など。要らなければ null</param>
/// <param name="Options">保存するときのオプション（保存できない形式は空）</param>
public sealed record FormatInfo(
    string Id, string Name, IReadOnlyList<string> Extensions, bool CanOpen, bool CanSave, bool KeepsTransparency,
    string? SizeTuningOption, string? Requirement, IReadOnlyList<ParameterInfo> Options);

/// <summary>フィルター 1 つ（list_filters の結果。設計書 F-14）</summary>
/// <param name="Id">フィルターの ID（apply_filter で指定する）</param>
/// <param name="Name">表示名</param>
/// <param name="Parameters">パラメーター（無いフィルターは空）</param>
public sealed record FilterInfo(string Id, string Name, IReadOnlyList<ParameterInfo> Parameters);

/// <summary>パラメーター 1 つ（フィルターのパラメーターと、形式のオプションで共用）</summary>
/// <param name="Key">値を渡すときのキー</param>
/// <param name="Name">表示名</param>
/// <param name="Kind">種類（integer / number / boolean / choice / color）</param>
/// <param name="Default">既定値</param>
/// <param name="Min">最小（integer・number のとき）</param>
/// <param name="Max">最大（integer・number のとき）</param>
/// <param name="Unit">単位（"px"・"%" など。無ければ null）</param>
/// <param name="Choices">選択肢（choice のとき）</param>
public sealed record ParameterInfo(
    string Key, string Name, string Kind, object Default, double? Min, double? Max, string? Unit,
    IReadOnlyList<ChoiceInfo>? Choices);

/// <summary>選択肢 1 つ</summary>
/// <param name="Value">値として渡す文字列</param>
/// <param name="Name">表示名</param>
public sealed record ChoiceInfo(string Value, string Name);

/// <summary>エンジンの記述を、MCP の結果の形にする</summary>
public static class CatalogInfo
{
    public static FormatInfo Describe(IImageFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        var encoder = format.Capabilities.HasFlag(FormatCapabilities.Encode) ? format.Encoder : null;

        return new FormatInfo(
            format.Id,
            format.DisplayName,
            format.Extensions,
            CanOpen: format.Capabilities.HasFlag(FormatCapabilities.Decode),
            CanSave: encoder is not null,
            KeepsTransparency: format.Capabilities.HasFlag(FormatCapabilities.Alpha),
            SizeTuningOption: encoder?.SizeTuning?.ParameterKey,
            format.Requirement,
            encoder?.Options.Select(Describe).ToArray() ?? []);
    }

    public static FilterInfo Describe(IImageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return new FilterInfo(filter.Id, filter.DisplayName, filter.Parameters.Select(Describe).ToArray());
    }

    public static ParameterInfo Describe(ParameterDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        bool hasRange = descriptor.Kind is ParameterKind.Integer or ParameterKind.Number;

        return new ParameterInfo(
            descriptor.Key,
            descriptor.DisplayName,
            KindName(descriptor.Kind),
            descriptor.Coerce(descriptor.Default), // 型をそろえた既定値（Integer は long、Number は double）
            hasRange ? descriptor.Min : null,
            hasRange ? descriptor.Max : null,
            descriptor.Unit,
            descriptor.Kind == ParameterKind.Choice
                ? descriptor.Choices?.Select(c => new ChoiceInfo(c.Value, c.DisplayName)).ToArray() ?? []
                : null);
    }

    /// <summary>
    /// ツールの引数の値（キー → JSON の値）を、記述に合わせて読む（設計書 F-14）。省略したキーは既定値にし、
    /// 範囲外の数値は範囲に丸める（丸めた値は ToDictionary で結果に返す）。
    /// 記述に無いキー・種類に合わない値（整数に小数など）・選択肢に無い値・色として読めない値はエラーにする
    /// （ParameterValues.Normalize は合わない値を黙って既定値にするので、その前に確かめる）
    /// </summary>
    /// <param name="descriptors">パラメーターの記述</param>
    /// <param name="values">引数の値。null なら、すべて既定値</param>
    /// <param name="owner">エラーの文に入れる持ち主（例: 「フィルター「ぼかし」」）</param>
    /// <exception cref="McpException">値が記述に合わない</exception>
    public static ParameterValues ReadValues(IReadOnlyList<ParameterDescriptor> descriptors,
        IReadOnlyDictionary<string, JsonElement>? values, string owner)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        var result = ParameterValues.Empty;
        foreach (var (key, element) in values ?? new Dictionary<string, JsonElement>())
        {
            var descriptor = descriptors.FirstOrDefault(d => string.Equals(d.Key, key, StringComparison.Ordinal));
            if (descriptor is null)
            {
                string keys = descriptors.Count > 0 ? string.Join("・", descriptors.Select(d => d.Key)) : "（ありません）";
                throw new McpException($"{owner}に、パラメーター「{key}」はありません。使えるキー: {keys}");
            }
            result = result.With(key, ReadValue(descriptor, element, owner));
        }
        return result.Normalize(descriptors);
    }

    /// <summary>値を、記述の順のキー → 値（long・double・bool・string）にする（結果の「使ったパラメーター」）</summary>
    public static IReadOnlyDictionary<string, object> ToDictionary(ParameterValues values,
        IReadOnlyList<ParameterDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(descriptors);
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var descriptor in descriptors)
        {
            if (values.ContainsKey(descriptor.Key)) result.Add(descriptor.Key, values[descriptor.Key]);
        }
        return result;
    }

    private static object ReadValue(ParameterDescriptor descriptor, JsonElement element, string owner)
    {
        string Wrong(string expected) =>
            $"{owner}のパラメーター「{descriptor.Key}」（{descriptor.DisplayName}）は、{expected}で指定してください"
            + $"（指定された値: {element.GetRawText()}）。";

        switch (descriptor.Kind)
        {
            case ParameterKind.Integer:
            case ParameterKind.Number:
            {
                bool integer = descriptor.Kind == ParameterKind.Integer;
                string expected = integer ? "整数" : "数値";
                if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out double number)
                    || !double.IsFinite(number))
                    throw new McpException(Wrong(expected));
                if (integer && Math.Floor(number) != number) throw new McpException(Wrong(expected));
                // 範囲外は Normalize が範囲に丸める（整数は long にする）
                return number;
            }

            case ParameterKind.Boolean:
                return element.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => throw new McpException(Wrong("true か false")),
                };

            case ParameterKind.Choice:
            {
                var choices = descriptor.Choices ?? [];
                string expected = "次のどれか（" + string.Join("・", choices.Select(c => $"{c.Value}: {c.DisplayName}")) + "）";
                if (element.ValueKind != JsonValueKind.String) throw new McpException(Wrong(expected));
                string choice = element.GetString()!;
                if (!choices.Any(c => string.Equals(c.Value, choice, StringComparison.Ordinal)))
                    throw new McpException(Wrong(expected));
                return choice;
            }

            case ParameterKind.Color:
            {
                const string expected = "#RRGGBB の形の色（16 進 6 桁。例: #FF0000）";
                if (element.ValueKind != JsonValueKind.String) throw new McpException(Wrong(expected));
                string color = element.GetString()!;
                if (color.Length != 7 || color[0] != '#' || color.AsSpan(1).ContainsAnyExcept(HexDigits))
                    throw new McpException(Wrong(expected));
                return color;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(descriptor), descriptor.Kind, null);
        }
    }

    private static readonly System.Buffers.SearchValues<char> HexDigits =
        System.Buffers.SearchValues.Create("0123456789ABCDEFabcdef");

    /// <summary>種類の名前（MCP の結果に書く形）</summary>
    public static string KindName(ParameterKind kind) => kind switch
    {
        ParameterKind.Integer => "integer",
        ParameterKind.Number => "number",
        ParameterKind.Boolean => "boolean",
        ParameterKind.Choice => "choice",
        ParameterKind.Color => "color",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
