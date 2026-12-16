using System.IO;
using BrightMerge.Core.Models;
using Microsoft.Win32;

namespace BrightMerge.App.Services;

/// <summary>
/// ファイル／フォルダ選択および書き出し先指定のための標準ダイアログを提供します。
/// </summary>
public sealed class FileDialogService
{
    public IReadOnlyList<string> PickImageFiles(string? initialDirectory)
    {
        var dialog = new OpenFileDialog
        {
            Title = "合成する画像を選択",
            Multiselect = true,
            Filter = "対応画像 (*.jpg;*.jpeg;*.png;*.tif;*.tiff)|*.jpg;*.jpeg;*.png;*.tif;*.tiff|すべてのファイル (*.*)|*.*"
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    public string? PickFolder(string? initialDirectory)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "連番画像が入っているフォルダを選択",
            Multiselect = false
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? PickExportSavePath(ExportFormat format, string defaultFileName, string? initialDirectory)
    {
        var (filter, defaultExt) = format switch
        {
            ExportFormat.Png => ("PNG 画像 (*.png)|*.png", ".png"),
            ExportFormat.Tiff8 => ("8bit TIFF 画像 (*.tiff;*.tif)|*.tiff;*.tif", ".tiff"),
            ExportFormat.Tiff16 => ("16bit TIFF 画像 (*.tiff;*.tif)|*.tiff;*.tif", ".tiff"),
            _ => ("JPEG 画像 (*.jpg;*.jpeg)|*.jpg;*.jpeg", ".jpg")
        };

        var dialog = new SaveFileDialog
        {
            Title = "合成結果を保存",
            Filter = filter,
            DefaultExt = defaultExt,
            AddExtension = true,
            FileName = defaultFileName
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
