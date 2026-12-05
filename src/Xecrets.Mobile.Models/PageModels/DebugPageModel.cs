#region Copyright and GPL License

/*
 * Xecrets Ez Mobile - Copyright © 2026 Svante Seleborg, All Rights Reserved.
 *
 * This code file is part of Xecrets Ez Mobile, an application that uses the Xecrets.Net library, parts of which in turn
 * are derived from AxCrypt as licensed under GPL v3 or later. This code is not derived from AxCrypt. It is separately
 * authored and copyrighted, and licensed only as follows unless explicitly licensed otherwise.
 *
 * Xecrets Ez Mobile is free software: you can redistribute it and/or modify it under the terms of the GNU General
 * Public License as published by the Free Software Foundation, either version 3 of the License, or (at your option) any
 * later version.
 *
 * No additional permission is granted beyond that license. If you incorporate this code into a larger work and
 * distribute that work to others, you are responsible for complying with the GNU General Public License version 3 or
 * later. See https://www.gnu.org/licenses/ for more information.
 *
 * Xecrets Ez Mobile is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the
 * implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more
 * details.
 *
 * You should have received a copy of the GNU General Public License along with Xecrets Ez Mobile. If not, see
 * <https://www.gnu.org/licenses/>.
 *
 * The source repository can be found at https://github.com/xecrets/xecrets-mobile please go there for more information,
 * suggestions and contributions. You may also visit https://www.axantum.com for more information about the author.
 */

#endregion Copyright and GPL License

using CommunityToolkit.Mvvm.Input;

using Xecrets.Core.Models;

using Xecrets.Mobile.Models.Abstractions;
using Xecrets.Mobile.Models.Models;

namespace Xecrets.Mobile.Models.PageModels;

/// <summary>
/// The page model of the debug page.
/// </summary>
public partial class DebugPageModel(
    ICrashTestService crashTestService,
    IFileService fileService,
    IPreviewService previewService,
    IAnsiEncodingService ansiEncodingService,
    IUserInterfaceService userInterfaceService)
    : PageModelBase(userInterfaceService)
{
    // The ANSI code pages that can be used instead of the default one, to test text in other code pages, with 0 for the
    // default one, whose name is completed with its code page.
    private static readonly (int CodePage, string Name)[] _ansiCodePages =
    [
        (0, "Default"),
        (1252, "1252 – Western European"),
        (1250, "1250 – Central European"),
        (1251, "1251 – Cyrillic"),
        (1253, "1253 – Greek"),
        (1254, "1254 – Turkish"),
        (1255, "1255 – Hebrew"),
        (1256, "1256 – Arabic"),
        (1257, "1257 – Baltic"),
        (1258, "1258 – Vietnamese"),
        (874, "874 – Thai"),
        (932, "932 – Japanese (Shift_JIS)"),
        (936, "936 – Simplified Chinese (GBK)"),
        (949, "949 – Korean"),
        (950, "950 – Traditional Chinese (Big5)"),
    ];

    /// <summary>
    /// The names of the ANSI code pages that can be used, the default one telling which one that is.
    /// </summary>
    public IList<string> AnsiCodePageNames { get; } = [.. _ansiCodePages.Select(codePage =>
        codePage.CodePage == 0 ? $"{codePage.Name} ({ansiEncodingService.DefaultCodePage})" : codePage.Name)];

    /// <summary>
    /// The index in <see cref="AnsiCodePageNames"/> of the ANSI code page that text without a byte order mark that is
    /// not UTF-8 is decoded in, until the app is restarted.
    /// </summary>
    public int AnsiCodePageIndex
    {
        get => Array.FindIndex(_ansiCodePages, codePage => codePage.CodePage == ansiEncodingService.CodePageOverride);
        set => ansiEncodingService.CodePageOverride = _ansiCodePages[value].CodePage;
    }

    // The files are only written when something is saved, and nothing is saved while the page is shown.
    private bool SettingsJsonExists() => File.Exists(fileService.DataFilePath);

    private bool DeviceSettingsJsonExists() => File.Exists(fileService.DeviceSettingsFilePath);

    [RelayCommand(CanExecute = nameof(SettingsJsonExists))]
    private Task ViewSettingsJsonAsync() => ViewJsonAsync(fileService.DataFilePath);

    [RelayCommand(CanExecute = nameof(DeviceSettingsJsonExists))]
    private Task ViewDeviceSettingsJsonAsync() => ViewJsonAsync(fileService.DeviceSettingsFilePath);

    private async Task ViewJsonAsync(string filePath)
    {
        FileInfo file = new(filePath);
        await previewService.PrepareTextAsync(new DecryptedFileInfo(
            filePath,
            file.Name,
            "text/plain",
            file.Length,
            PreviewKind.Text,
            FileTimes.UtcNow),
            EncryptedWithParameters.Empty);
        await UserInterfaceService.NavigateToAsync(AppDestination.View);
    }

    [RelayCommand]
    private Task ViewCacheAsync() => UserInterfaceService.NavigateToAsync(AppDestination.CacheBrowser);

    [RelayCommand]
    private Task ArmEncryptManaged() =>
        ArmAndReturnAsync(CrashTestOperation.Encrypt, native: false);

    [RelayCommand]
    private Task ArmEncryptNative() =>
        ArmAndReturnAsync(CrashTestOperation.Encrypt, native: true);

    [RelayCommand]
    private Task ArmDecryptManaged() =>
        ArmAndReturnAsync(CrashTestOperation.Decrypt, native: false);

    [RelayCommand]
    private Task ArmDecryptNative() =>
        ArmAndReturnAsync(CrashTestOperation.Decrypt, native: true);

    [RelayCommand]
    private Task ArmViewManaged() =>
        ArmAndReturnAsync(CrashTestOperation.View, native: false);

    [RelayCommand]
    private Task ArmViewNative() =>
        ArmAndReturnAsync(CrashTestOperation.View, native: true);

    private async Task ArmAndReturnAsync(CrashTestOperation operation, bool native)
    {
        crashTestService.Arm(operation, native);
        await UserInterfaceService.GoBackAsync(null);
    }
}
