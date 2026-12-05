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

using System.Text;

using NUnit.Framework;

using Xecrets.Core.Models;
using Xecrets.Mobile.Models.Models;
using Xecrets.Mobile.Models.Services;
using Xecrets.Mobile.Models.Utilities;

namespace Xecrets.Mobile.Models.Test;

[TestFixture]
public sealed class PreviewMetadataFormatterTests
{
    [Test]
    public void TextTellsItsCharset()
    {
        PreviewState state = CreateText([.. Encoding.GetEncoding(1252).GetBytes("Äpfel")], Encoding.GetEncoding(1252));

        Assert.That(PreviewMetadataFormatter.Format(state), Is.EqualTo($"{string.Format(MobileTexts.FileSizeFormat, 5)}, text/plain, windows-1252"));
    }

    [Test]
    public void TextWithAByteOrderMarkTellsIt()
    {
        PreviewState state = CreateText([.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("text")], Encoding.Unicode);
        string charset = string.Format(MobileTexts.TextEncodingWithByteOrderMarkFormat, "utf-16");

        Assert.That(PreviewMetadataFormatter.Format(state), Is.EqualTo($"{string.Format(MobileTexts.FileSizeFormat, 10)}, text/plain, {charset}"));
    }

    [Test]
    public void SavedTextTellsTheCharsetItIsSavedIn()
    {
        PreviewState state = CreateText([.. Encoding.Unicode.Preamble, .. Encoding.Unicode.GetBytes("text")], Encoding.Unicode);

        state.UpdateText("edited"u8.ToArray(), new UTF8Encoding(false));

        Assert.That(PreviewMetadataFormatter.Format(state), Is.EqualTo($"{string.Format(MobileTexts.FileSizeFormat, 6)}, text/plain, utf-8"));
    }

    [Test]
    public void WhatIsNotTextHasNoCharset()
    {
        using FakeTransientFileService transient = new();
        PreviewState state = new();

        state.SetFile(
            new DecryptedFileInfo("", "a.pdf", "application/pdf", 8, PreviewKind.External, FileTimes.UtcNow),
            EncryptedWithParameters.Empty,
            transient.CreateHandoffFile("a.pdf"));

        Assert.That(PreviewMetadataFormatter.Format(state), Is.EqualTo($"{string.Format(MobileTexts.FileSizeFormat, 8)}, application/pdf"));
    }

    private static PreviewState CreateText(byte[] plaintext, Encoding textEncoding)
    {
        PreviewState state = new();
        state.SetText(
            new DecryptedFileInfo("", "a.txt", "text/plain", plaintext.Length, PreviewKind.Text, FileTimes.UtcNow),
            plaintext,
            textEncoding,
            EncryptedWithParameters.Empty);

        return state;
    }
}
