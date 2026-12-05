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

using System.Diagnostics.CodeAnalysis;

using NUnit.Framework;

using Xecrets.Common.Implementation;
using Xecrets.Common.Models;
using Xecrets.Core.Abstractions;
using Xecrets.Core.Models;
using Xecrets.Mobile.Models.Abstractions;
using Xecrets.Mobile.Models.Data;
using Xecrets.Mobile.Models.Models;
using Xecrets.Mobile.Models.PageModels;
using Xecrets.Mobile.Models.Services;
using Xecrets.Mobile.Models.Utilities;

namespace Xecrets.Mobile.Models.Test;

[TestFixture]
public sealed class PendingFileTests
{
    private readonly List<TransientFileService> _transients = [];

    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory().FullName;
        _transients.Clear();
    }

    [TearDown]
    public async Task TearDown()
    {
        // Files are wiped in the background, which is done once the sweeps asked for after them are.
        foreach (TransientFileService transient in _transients)
        {
            await WhenSweptAsync(transient);
        }

        // A wipe removes the cache directory itself once it is empty.
        if (!Directory.Exists(_directory))
        {
            return;
        }

        foreach (string file in Directory.GetFiles(_directory, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_directory, recursive: true);
    }

    [TestCase("input.txt", false)]
    [TestCase("input.txt", true)]
    [TestCase("input.axx", false)]
    [TestCase("input.axx", true)]
    public async Task WipedIncomingFileIsDiscardedWithoutAuthenticationOrProcessing(string name, bool authenticated)
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanReceiveIncomingFiles = true };
        TestProfileService profile = new() { IsAuthenticated = authenticated };
        IncomingFileService incoming = new(profile,null!, null!, null!, null!, new FakeCrashLogService(), userInterface);
        ITransientFile incomingFile = transient.CreateIncomingFile(name);
        string path = incomingFile.FilePath;
        await incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            await File.WriteAllTextAsync(path, "input");
            return new IncomingFileInfo(incomingFile, name, "application/octet-stream");
        }));

        await transient.SweepAllAsync();
        await incoming.ProcessPendingAsync();

        // Recreating the file must not revive a request that was already discarded.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "replacement");
        await incoming.ProcessPendingAsync();

        Assert.That(userInterface.Destinations, Is.Empty);
        Assert.That(userInterface.Messages, Is.Empty);
    }

    [Test]
    public async Task OnlyFirstIncomingFileIsAcceptedWhileAuthenticationIsPending()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanProcessIncomingFiles = true, CanReceiveIncomingFiles = true };
        IncomingFileService incoming = new(new TestProfileService(),null!, null!, null!, null!, new FakeCrashLogService(), userInterface);
        int receivedCount = 0;

        Task Receive(string name) => incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            receivedCount++;
            ITransientFile file = transient.CreateIncomingFile(name);
            await File.WriteAllTextAsync(file.FilePath, name);
            return new IncomingFileInfo(file, name, "text/plain");
        }));

        await Task.WhenAll(Receive("first.txt"), Receive("second.txt"));

        Assert.That(receivedCount, Is.EqualTo(1));
        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.Login]));
    }

    [Test]
    public async Task IncomingFileIsDiscardedWhileAnotherWorkflowIsActive()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new();
        IncomingFileService incoming = new(new TestProfileService(),null!, null!, null!, null!, new FakeCrashLogService(), userInterface);
        int receivedCount = 0;

        await incoming.ReceiveAsync(new TestIncomingFileSource(() =>
        {
            receivedCount++;
            return Task.FromResult(new IncomingFileInfo(null!, "file.txt", "text/plain"));
        }));

        Assert.That(receivedCount, Is.Zero);
        Assert.That(userInterface.Destinations, Is.Empty);
    }

    [Test]
    public async Task PendingIncomingMessageDisplaysOnceWithoutAuthentication()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanReceiveIncomingFiles = true };
        IncomingFileService incoming = new(new TestProfileService(),null!, null!, null!, null!, new FakeCrashLogService(), userInterface);

        await incoming.ReceiveMessageAsync(MobileTexts.DialogTextIncomingFileAccessDenied);
        await incoming.ProcessPendingAsync();
        await incoming.ProcessPendingAsync();

        Assert.That(userInterface.Messages, Is.EqualTo([MobileTexts.DialogTextIncomingFileAccessDenied]));
        Assert.That(userInterface.Destinations, Is.Empty);
    }

    [TestCase("input.txt", false, AppDestination.EncryptResult)]
    [TestCase("input.txt", true, AppDestination.Preview)]
    [TestCase("input.axx", true, AppDestination.Preview)]
    public async Task ExistingIncomingFileProcessesAfterSignIn(string name, bool isEncrypted, AppDestination destination)
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanProcessIncomingFiles = true, CanReceiveIncomingFiles = true };
        TestProfileService profile = new();
        TestCoreServices core = new();
        PreviewService preview = new(core, profile, transient, new PreviewState(), new DecryptionPasswordRequestState(), new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        IncomingFileService incoming = new(profile,preview,
            new EncryptionPreparationService(new EncryptRequestFactory(profile, new RunningOperation(new ScriptedUserInterface())), profile, transient, core, new RunningOperation(new ScriptedUserInterface())), new FlowContext(), core, new FakeCrashLogService(), userInterface);
        await incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            ITransientFile file = transient.CreateIncomingFile(name);
            await File.WriteAllBytesAsync(file.FilePath, isEncrypted ? [0xe0] : [0x00]);
            return new IncomingFileInfo(file, name, "application/octet-stream");
        }));
        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.Login]));

        profile.IsAuthenticated = true;
        await incoming.ProcessPendingAsync();
        await incoming.ProcessPendingAsync();

        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.Login, destination]));
        Assert.That(userInterface.Messages, Is.Empty);
    }

    /// <summary>
    /// The name is the one shown to the user, not that of the copy, where characters not allowed in file names are
    /// replaced.
    /// </summary>
    [Test]
    public async Task ReceivedFileIsNamedWhenAPasswordIsAskedFor()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanProcessIncomingFiles = true, CanReceiveIncomingFiles = true };
        TestProfileService profile = new() { IsAuthenticated = true, KnowsPassword = false };
        TestCoreServices core = new();
        PreviewService preview = new(core, profile, transient, new PreviewState(), new DecryptionPasswordRequestState(), new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        IncomingFileService incoming = new(profile, preview, null!, new FlowContext(), core, new FakeCrashLogService(), userInterface);
        await incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            ITransientFile file = transient.CreateIncomingFile("Report: 2026.axx");
            await File.WriteAllBytesAsync(file.FilePath, [0xe0]);
            return new IncomingFileInfo(file, "Report: 2026.axx", "application/octet-stream");
        }));

        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.EnterPassword]));
        Assert.That(
            userInterface.Payloads,
            Is.EqualTo([new DecryptionPasswordsPayload(DecryptionPasswordsIntent.Add, "Report: 2026.axx")]));
        preview.CancelPasswordRequest();
    }

    [Test]
    public async Task IncomingFileNamedAsEncryptedButNotEncryptedIsOnlyReported()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanProcessIncomingFiles = true, CanReceiveIncomingFiles = true };
        TestProfileService profile = new() { IsAuthenticated = true };
        TestCoreServices core = new();
        IncomingFileService incoming = new(profile,null!, null!, new FlowContext(), core, new FakeCrashLogService(), userInterface);
        string path = "";
        await incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            ITransientFile file = transient.CreateIncomingFile("input.axx");
            path = file.FilePath;
            await File.WriteAllBytesAsync(path, [0x00]);
            return new IncomingFileInfo(file, "input.axx", "application/octet-stream");
        }));

        await incoming.ProcessPendingAsync();

        Assert.That(userInterface.Destinations, Is.Empty);
        Assert.That(userInterface.Messages, Is.EqualTo([string.Format(MobileTexts.DialogTextNotEncryptedFormat, "input.axx")]));
        await WhenSweptAsync(transient);
        Assert.That(File.Exists(path), Is.False);
    }

    [Test]
    public async Task ReceivedFileIsWipedOnceEncrypted()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanProcessIncomingFiles = true, CanReceiveIncomingFiles = true };
        TestProfileService profile = new() { IsAuthenticated = true };
        TestCoreServices core = new();
        IncomingFileService incoming = new(profile,null!,
            new EncryptionPreparationService(new EncryptRequestFactory(profile, new RunningOperation(new ScriptedUserInterface())), profile, transient, core, new RunningOperation(new ScriptedUserInterface())), new FlowContext(), core, new FakeCrashLogService(), userInterface);
        string path = "";
        await incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            ITransientFile file = transient.CreateIncomingFile("input.txt");
            path = file.FilePath;
            await File.WriteAllBytesAsync(path, [0x00]);
            return new IncomingFileInfo(file, "input.txt", "text/plain");
        }));
        await WhenSweptAsync(transient);

        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.EncryptResult]));
        Assert.That(File.Exists(path), Is.False);
        Assert.That(Directory.GetFiles(_directory, "*", SearchOption.AllDirectories), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task FileWaitingForSignInIsWipedWhenReplacedByAMessage()
    {
        TransientFileService transient = CreateTransientService();
        TestUserInterfaceService userInterface = new() { CanReceiveIncomingFiles = true };
        IncomingFileService incoming = new(new TestProfileService(),null!, null!, null!, null!, new FakeCrashLogService(), userInterface);
        string path = "";
        await incoming.ReceiveAsync(new TestIncomingFileSource(async () =>
        {
            ITransientFile file = transient.CreateIncomingFile("input.txt");
            path = file.FilePath;
            await File.WriteAllTextAsync(path, "input");
            return new IncomingFileInfo(file, "input.txt", "text/plain");
        }));

        await incoming.ReceiveMessageAsync(MobileTexts.DialogTextIncomingFileAccessDenied);
        await WhenSweptAsync(transient);

        Assert.That(File.Exists(path), Is.False);
    }

    [Test]
    public async Task EncryptedInputIsWipedOncePrepared()
    {
        TransientFileService transient = CreateTransientService();
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        await File.WriteAllTextAsync(encryptedFile.FilePath, "input");
        TestProfileService profile = new() { IsAuthenticated = true };
        PreviewService preview = new(new TestCoreServices(), profile, transient, new PreviewState(), new DecryptionPasswordRequestState(), new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());

        Assert.That(await preview.PrepareImportedAsync(encryptedFile), Is.EqualTo(PreviewPreparationStatus.Prepared));
        await WhenSweptAsync(transient);

        Assert.That(File.Exists(encryptedFile.FilePath), Is.False);
    }

    [Test]
    public async Task EncryptedInputIsKeptWhileAPasswordIsAskedForAndWipedWhenCancelled()
    {
        TransientFileService transient = CreateTransientService();
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        await File.WriteAllTextAsync(encryptedFile.FilePath, "input");
        PreviewService preview = new(new TestCoreServices(), new TestProfileService(), transient, new PreviewState(), new DecryptionPasswordRequestState(), new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());

        Assert.That(await preview.PrepareImportedAsync(encryptedFile), Is.EqualTo(PreviewPreparationStatus.WrongPassword));
        await WhenSweptAsync(transient);
        Assert.That(File.Exists(encryptedFile.FilePath), Is.True);

        preview.CancelPasswordRequest();
        await WhenSweptAsync(transient);
        Assert.That(File.Exists(encryptedFile.FilePath), Is.False);
    }

    [Test]
    public async Task LeavingThePasswordPageCancelsTheRequestToShowAFile()
    {
        TransientFileService transient = CreateTransientService();
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        await File.WriteAllTextAsync(encryptedFile.FilePath, "input");
        DecryptionPasswordRequestState request = new();
        PreviewService preview = new(new TestCoreServices(), new TestProfileService(), transient, new PreviewState(), request, new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        await preview.PrepareImportedAsync(encryptedFile);
        EnterPasswordPageModel page = new(preview, new TestWorkFolderOperationService(), new TestProfileService(), null!, new RunningOperation(new ScriptedUserInterface()), new TestUserInterfaceService());

        page.CancelPreviewRequest();
        await WhenSweptAsync(transient);

        Assert.That(request.HasPendingRequest, Is.False);
        Assert.That(File.Exists(encryptedFile.FilePath), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MissingPasswordInputCancelsAndClosesPage(bool deleteDirectory)
    {
        TransientFileService transient = CreateTransientService();
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        string path = encryptedFile.FilePath;
        await File.WriteAllTextAsync(path, "input");
        DecryptionPasswordRequestState request = new();
        request.Set(encryptedFile);
        if (deleteDirectory)
        {
            await transient.SweepAllAsync();
        }
        else
        {
            File.Delete(path);
        }

        PreviewService preview = new(null!, null!, transient, new PreviewState(), request, new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        TestUserInterfaceService userInterface = new();
        EnterPasswordPageModel page = new(
            preview, new TestWorkFolderOperationService(), new TestProfileService(), null!,
            new RunningOperation(new ScriptedUserInterface()), userInterface)
        {
            Password = "password",
        };
        page.Initialize(new DecryptionPasswordsPayload(DecryptionPasswordsIntent.Add, "input.axx"));
        await page.SubmitCommand.ExecuteAsync(null);

        Assert.That(request.HasPendingRequest, Is.False);
        Assert.That(page.Password, Is.Empty);
        Assert.That(page.ErrorText, Is.Empty);
        Assert.That(page.IsBusy, Is.False);
        Assert.That(userInterface.BackCount, Is.EqualTo(1));
        Assert.That(userInterface.Destinations, Is.Empty);
        Assert.That(userInterface.Messages, Is.Empty);
        Assert.That(await preview.PrepareWithPasswordAsync("password"), Is.EqualTo(PreviewPreparationStatus.Cancelled));
    }

    [Test]
    public async Task WrongPasswordKeepsRequestAndCorrectPasswordCompletesIt()
    {
        TransientFileService transient = CreateTransientService();
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        await File.WriteAllTextAsync(encryptedFile.FilePath, "input");
        DecryptionPasswordRequestState request = new();
        TestProfileService profile = new();
        PreviewState state = new();
        PreviewService preview = new(new TestCoreServices(), profile, transient, state, request, new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        Assert.That(await preview.PrepareImportedAsync(encryptedFile), Is.EqualTo(PreviewPreparationStatus.WrongPassword));

        TestUserInterfaceService userInterface = new();
        EnterPasswordPageModel page = new(preview, new TestWorkFolderOperationService(), profile, null!,
            new RunningOperation(new ScriptedUserInterface()), userInterface)
        {
            Password = "wrong",
        };
        page.Initialize(new DecryptionPasswordsPayload(DecryptionPasswordsIntent.Add, "input.axx"));
        await page.SubmitCommand.ExecuteAsync(null);
        Assert.That(request.HasPendingRequest, Is.True);
        Assert.That(page.ErrorText, Is.EqualTo(MobileTexts.DialogTextWrongPasswordOpen));
        Assert.That(userInterface.BackCount, Is.Zero);

        page.Password = "password";
        await page.SubmitCommand.ExecuteAsync(null);
        Assert.That(request.HasPendingRequest, Is.False);
        Assert.That(page.Password, Is.Empty);
        Assert.That(page.ErrorText, Is.Empty);
        Assert.That(state.Text, Is.EqualTo("decrypted"));
        Assert.That(profile.RecordedPasswords, Is.EqualTo(["password"]));
        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.Preview]));
        Assert.That(userInterface.Replacements, Is.EqualTo([AppDestination.Preview]));
    }

    [Test]
    public async Task MissingImportedInputDoesNotCreatePasswordRequest()
    {
        TestProfileService profile = new();
        using FakeTransientFileService transient = new();
        DecryptionPasswordRequestState request = new();
        request.Set(transient.CreateEncryptedInputFile("old.axx"));
        PreviewService preview = new(null!, profile, null!, new PreviewState(), request, new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());

        Assert.That(await preview.PrepareImportedAsync(transient.CreateIncomingFile("missing.axx")),
            Is.EqualTo(PreviewPreparationStatus.Cancelled));
        Assert.That(request.HasPendingRequest, Is.False);
    }

    [Test]
    public async Task UnreadableImportedInputIsNotTreatedAsMissing()
    {
        PreviewService preview = new(null!, new TestProfileService(), null!,
            new PreviewState(), new DecryptionPasswordRequestState(), new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        using FakeTransientFileService transient = new();
        ITransientFile unreadable = transient.CreateIncomingFile("unreadable.axx");
        Directory.CreateDirectory(unreadable.FilePath);

        await Assert.ThatAsync(async () => await preview.PrepareImportedAsync(unreadable),
            Throws.TypeOf<UnauthorizedAccessException>());
    }

    [Test]
    public async Task MissingOutputDirectoryIsNotTreatedAsMissingInput()
    {
        TransientFileService transient = CreateTransientService();
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        await File.WriteAllTextAsync(encryptedFile.FilePath, "input");
        DecryptionPasswordRequestState request = new();
        request.Set(encryptedFile);
        PreviewService preview = new(new TestCoreServices(new DirectoryNotFoundException("output failed")),
            new TestProfileService(), transient, new PreviewState(), request, new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());

        await Assert.ThatAsync(async () => await preview.PrepareWithPasswordAsync("password"),
            Throws.TypeOf<DirectoryNotFoundException>().With.Message.EqualTo("output failed"));
        Assert.That(request.HasPendingRequest, Is.True);
    }

    [Test]
    public async Task ExitClearsPasswordRequestBeforeWiping()
    {
        DecryptionPasswordRequestState request = new();
        bool pendingWhenWiped = true;
        TransientFileService transient = new(new TestFileService(_directory),
            new TestFileWiper(() => pendingWhenWiped = request.HasPendingRequest), new FakeCrashLogService(),
            new FakeEzLogging());
        ITransientFile encryptedFile = transient.CreateEncryptedInputFile("input.axx");
        string path = encryptedFile.FilePath;
        await File.WriteAllTextAsync(path, "input");
        request.Set(encryptedFile);
        TestProfileService profile = new() { IsAuthenticated = true };
        PreviewService preview = new(null!, profile, transient, new PreviewState(), request, new RunningOperation(new ScriptedUserInterface()), new FakeCrashLogService(), new AnsiEncodingService());
        TestUserInterfaceService userInterface = new();
        GrantCleanupService grantCleanup = new(
            new MobileDataStore(new TestFileService(_directory), new FakeCrashLogService(), new FakeEzLogging(),
                TimeProvider.System, new ProtectedPayload()),
            new FakeFileAccess(null!),
            new FakeCrashLogService());
        SessionExitService exit = new(preview, request, transient, grantCleanup, profile, userInterface);

        await exit.ExitAsync();
        await WhenSweptAsync(transient);

        Assert.That(request.HasPendingRequest, Is.False);
        Assert.That(pendingWhenWiped, Is.False);
        Assert.That(File.Exists(path), Is.False);
        Assert.That(profile.IsAuthenticated, Is.False);
        Assert.That(userInterface.Destinations, Is.EqualTo([AppDestination.Login]));
        Assert.That(await preview.PrepareWithPasswordAsync("password"), Is.EqualTo(PreviewPreparationStatus.Cancelled));
    }

    private TransientFileService CreateTransientService()
    {
        TransientFileService transient = new(new TestFileService(_directory), new TestFileWiper(), new FakeCrashLogService(),
            new FakeEzLogging());
        _transients.Add(transient);
        return transient;
    }

    // Sweeps are done in the order asked for, so one asked for now is done once those asked for before it are. With
    // the largest age, it wipes nothing itself.
    private static Task WhenSweptAsync(TransientFileService transient) =>
        transient.SweepAsync(TimeSpan.MaxValue).WaitAsync(TimeSpan.FromSeconds(5));

    private sealed class TestUserInterfaceService : IUserInterfaceService
    {
        public bool IsShellAvailable => true;
        public bool CanProcessIncomingFiles { get; init; }
        public bool CanReceiveIncomingFiles { get; init; }
        public string CurrentLocation => "";
        public bool IsNavigating => false;
        public IReadOnlyDictionary<string, string> IconMap => throw new NotSupportedException();
        public List<AppDestination> Destinations { get; } = [];
        public List<object?> Payloads { get; } = [];
        public List<AppDestination> Replacements { get; } = [];
        public List<string> Messages { get; } = [];
        public int BackCount { get; private set; }
        public Task InvokeOnMainThreadAsync(Func<Task> action) => action();
        public Task DisplayMessageAsync(string message)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
        public Task<bool> DisplayConfirmationAsync(string message, string accept, string cancel) => throw new NotSupportedException();
        public Task<string?> DisplayPromptAsync(string message, string initialValue) => throw new NotSupportedException();
        public Task<SaveChangesChoice> DisplaySaveChangesAsync(string message) => throw new NotSupportedException();
        public Task DisplayTransientMessageAsync(string message) => DisplayMessageAsync(message);
        public Task NavigateToAsync(AppDestination destination, object? parameter)
        {
            Destinations.Add(destination);
            Payloads.Add(parameter);
            return Task.CompletedTask;
        }
        public Task NavigateReplacingAsync(AppDestination destination, object? parameter)
        {
            Replacements.Add(destination);
            return NavigateToAsync(destination, parameter);
        }
        public Task GoBackAsync(object? parameter)
        {
            if (parameter is not null)
            {
                throw new NotSupportedException();
            }

            BackCount++;
            return Task.CompletedTask;
        }
        public Task OpenBrowserAsync(string url) => throw new NotSupportedException();

        public Task SetSensitiveClipboardTextAsync(string text, bool confirm) => throw new NotSupportedException();
    }

    private sealed class TestProfileService : IProfileService
    {
        public string CurrentEmail => "test@example.com";
        public string CurrentPassword => throw new NotSupportedException();
        public bool IsAuthenticated { get; set; }
        public bool KnowsPassword { get; init; } = true;
        public List<string> RecordedPasswords { get; } = [];
        public Task<bool> HasProfileAsync() => Task.FromResult(true);
        public Task<SignInKey?> LoadProfileAsync() => throw new NotSupportedException();
        public Task<ProfileActionResult> CreateProfileAsync(string email, string password) => throw new NotSupportedException();
        public Task<ProfileActionResult> ChangeProfileAsync(string email, string password) => throw new NotSupportedException();
        public Task<ProfileActionResult> LoginAsync(string password) => throw new NotSupportedException();
        public Task ResetProfileAsync(string password) => throw new NotSupportedException();
        public void SignOut() => IsAuthenticated = false;
        public Identity GetIdentity() => new(IsAuthenticated && KnowsPassword ? "password" : "profile", []);
        public IReadOnlyList<PasswordUsage> GetExtraPasswords() => [];
        public Task RecordExtraPasswordUseAsync(string password)
        {
            RecordedPasswords.Add(password);
            return Task.CompletedTask;
        }
        public Task AddExtraPasswordAsync(string password) => throw new NotSupportedException();
        public Task RemoveExtraPasswordAsync(string password) => throw new NotSupportedException();
        public Task<PrivateKeyCounts> GetPrivateKeyCountsAsync() => throw new NotSupportedException();
        public PublicKey GetPublicKey() => new("me@example.com", "me");
    }

    private sealed class TestCoreServices(Exception? decryptionFailure = null) : ICoreServices
    {
        public async Task<bool> IsEncryptedAsync(Func<Task<Stream>> openReadAsync)
        {
            await using Stream stream = await openReadAsync();
            return stream.ReadByte() == 0xe0;
        }

        public Task EncryptAsync(Stream cleartext, Stream encrypted, EncryptRequest request) => cleartext.CopyToAsync(encrypted);
        public Task<IDecryptionSession> OpenDecryptionAsync(Stream encrypted, DecryptRequest request) =>
            Task.FromResult<IDecryptionSession>(new TestDecryptionSession(request.Identities[0].Passphrase == "password", decryptionFailure));
        public Task<KeyPair> CreateKeyPairAsync(string email, string passphrase, DateTimeOffset createdUtc) => throw new NotSupportedException();
        public Task<KeyPair> ChangeKeyPairAsync(KeyPair keyPair, string email, string passphrase) => throw new NotSupportedException();
        public bool TryLoadKeyPair(ReadOnlyMemory<byte> encryptedKeyPair, IReadOnlyList<string> passphrases,
            [NotNullWhen(true)] out LoadedKeyPair? loadedKeyPair) => throw new NotSupportedException();
        public string ExportPublicKey(PublicKey publicKey) => throw new NotSupportedException();
        public PublicKey? ImportPublicKey(string serializedPublicKey) => throw new NotSupportedException();
        public PrivateKeyImportResult ImportPrivateKeys(string serializedAccounts, PrivateKeyImportRequest request) => throw new NotSupportedException();
        public bool TryParseEmail(string email, [NotNullWhen(true)] out string? address) => throw new NotSupportedException();
    }

    private sealed class TestDecryptionSession(bool isDecryptable, Exception? failure) : IDecryptionSession
    {
        public bool IsDecryptable => isDecryptable;
        public string OriginalFileName => "input.txt";
        public DateTime CreationTimeUtc => DateTime.UnixEpoch;
        public DateTime LastAccessTimeUtc => DateTime.UnixEpoch;
        public DateTime LastWriteTimeUtc => DateTime.UnixEpoch;
        public EncryptedWithParameters EncryptedWithParameters => EncryptedWithParameters.Empty;
        public async Task DecryptAsync(Stream cleartext)
        {
            if (failure is not null)
            {
                throw failure;
            }

            await cleartext.WriteAsync(new ReadOnlyMemory<byte>([.. "decrypted"u8]));
        }
        public void Dispose() { }
    }

    private sealed class TestWorkFolderOperationService : IWorkFolderOperationService
    {
        public bool HasPendingPasswordRequest => false;
        public Task<FileOperationOutcome> TransformAsync(
            FileReference file,
            WorkFolderOperation operation,
            FolderContents contents,
            IFileCompletionReporter reporter) => throw new NotSupportedException();
        public Task<FileOperationOutcome> EncryptElsewhereAsync(FileReference file) => throw new NotSupportedException();
        public Task<FileOperationOutcome> DecryptElsewhereWithKnownPasswordsAsync(FileReference file) =>
            throw new NotSupportedException();
        public Task<FileOperationOutcome> DecryptPendingWithPasswordAsync(string password) =>
            throw new NotSupportedException();
        public void CancelPasswordRequest() => throw new NotSupportedException();
        public Task<FileOperationOutcome> WaitForPasswordRequestAsync() => throw new NotSupportedException();
    }

    private sealed class TestFileWiper(Action? onWipe = null) : IFileWiper
    {
        public Task<bool> CanWipeAsync(IWritableFile file) => throw new NotSupportedException();
        public Task<FileWipeStatus> WipeAsync(IWritableFile file, bool isOnDevice)
        {
            onWipe?.Invoke();
            return new FileWiper(new FakeCrashLogService()).WipeAsync(file, isOnDevice);
        }
    }

    private sealed class TestFileService(string directory) : IFileService
    {
        public string CacheDirectory => directory;
        public string AppDataDirectory => throw new NotSupportedException();
        public string PlatformId => throw new NotSupportedException();
        public Task<bool> OpenInAsync(string filePath, string displayName) => throw new NotSupportedException();
        public Task<bool> SendToAsync(string filePath, string displayName, string contentType) => throw new NotSupportedException();
        public Task<bool> CanViewFileAsync(DecryptedFileInfo file) => throw new NotSupportedException();
        public Task<bool> ViewFileAsync(DecryptedFileInfo file) => throw new NotSupportedException();
        public bool IsSelfHandoffReference(string reference) => throw new NotSupportedException();
    }
}
