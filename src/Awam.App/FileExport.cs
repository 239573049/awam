using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using AwAUI.Platform;

namespace Awam.App;

public readonly record struct TextExportResult(bool Saved, bool Canceled, string? Error);

/// <summary>Shared AwAUI StorageProvider save helper for CSV history exports and diagnostics text files.</summary>
public static class FileExport
{
    public static async Task<TextExportResult> SaveTextAsync(
        StorageProvider? provider,
        string title,
        string suggestedFileName,
        string defaultExtension,
        string fileTypeName,
        string pattern,
        string content)
    {
        if (provider is null) return new TextExportResult(false, false, Loc.T("当前平台没有提供原生文件选择器。"));
        try
        {
            var type = new FilePickerFileType(fileTypeName);
            type.Patterns.Add(pattern);
            var options = new FilePickerOptions
            {
                Title = title,
                SuggestedFileName = suggestedFileName,
                DefaultExtension = defaultExtension,
            };
            options.FileTypes.Add(type);
            var file = await provider.SaveFileAsync(options).ConfigureAwait(true);
            if (file is null) return new TextExportResult(false, true, null);
            await using var stream = await file.OpenWriteAsync().ConfigureAwait(true);
            byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(content);
            await stream.WriteAsync(bytes).ConfigureAwait(true);
            await stream.FlushAsync().ConfigureAwait(true);
            return new TextExportResult(true, false, null);
        }
        catch (Exception ex)
        {
            return new TextExportResult(false, false, ex.Message);
        }
    }
}
