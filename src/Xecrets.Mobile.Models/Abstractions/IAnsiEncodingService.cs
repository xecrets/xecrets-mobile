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

namespace Xecrets.Mobile.Models.Abstractions;

/// <summary>
/// The encoding of text without a byte order mark that is not UTF-8, which is the ANSI code page that Windows uses for
/// such text in the culture.
/// </summary>
public interface IAnsiEncodingService
{
    /// <summary>
    /// The code page that is used instead of <see cref="DefaultCodePage"/>, as chosen on the debug page to test text in
    /// other code pages, or 0 for that. It is not saved.
    /// </summary>
    int CodePageOverride { get; set; }

    /// <summary>
    /// The code page used without a <see cref="CodePageOverride"/>, which is the ANSI code page of the current culture,
    /// or Windows-1252 for a culture without one.
    /// </summary>
    int DefaultCodePage { get; }

    /// <summary>
    /// The encoding of <see cref="CodePageOverride"/> if it is set, and otherwise of <see cref="DefaultCodePage"/>.
    /// </summary>
    Encoding Encoding { get; }
}
