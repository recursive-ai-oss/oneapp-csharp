using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using OnePlatform.Security;

namespace OneApp.Update;

/// <summary>Where an <see cref="AppUpdater"/> is in its work.</summary>
public enum UpdateState
{
    /// <summary>Nothing has been checked yet.</summary>
    Idle,

    /// <summary>The manifest is being fetched and verified.</summary>
    Checking,

    /// <summary>The running version is the newest the manifest offers.</summary>
    UpToDate,

    /// <summary>A newer version is offered; <see cref="AppUpdater.Available"/> describes it.</summary>
    Available,

    /// <summary>The newer version is being downloaded; <see cref="AppUpdater.Progress"/> says how far.</summary>
    Downloading,

    /// <summary>The newer version is downloaded and verified, ready for <see cref="AppUpdater.ApplyAsync"/>.</summary>
    Ready,

    /// <summary>The files are being replaced; the app is about to restart.</summary>
    Applying,

    /// <summary>The last step failed; <see cref="AppUpdater.LastError"/> says why. The installed version is untouched.</summary>
    Failed,
}

/// <summary>A release offered by a manifest.</summary>
/// <param name="Version">Its version.</param>
/// <param name="Notes">Release notes in plain text, or null.</param>
/// <param name="Size">The download's length in bytes.</param>
/// <param name="Published">When it was published, or null.</param>
public sealed record UpdateInfo(string Version, string? Notes, long Size, DateTimeOffset? Published);

/// <summary>The kind of installation this process runs from, which decides how it is updated.</summary>
public enum InstallKind
{
    /// <summary>An AppImage file: replaced by rename.</summary>
    AppImage,

    /// <summary>A Windows per-user install folder: swapped after the app exits.</summary>
    WindowsFolder,

    /// <summary>A Windows MSIX package: installed over by the system.</summary>
    Msix,

    /// <summary>A macOS app bundle: replaced after checking the signing team.</summary>
    MacApp,

    /// <summary>Installed by something else (a deb through apt, a store, a plain folder); not updated here.</summary>
    Managed,
}

/// <summary>
/// Checks a signed update manifest, downloads the newer version, checks its size and hash, and installs it and restarts the app.
/// </summary>
/// <remarks>
/// <para>
/// The manifest address and the public key it must be signed with come from the project (<c>OneAppUpdateUrl</c> and <c>OneAppUpdateKey</c>, written into the app
/// at build time) or from <see cref="AppUpdaterOptions"/>. A manifest that is unsigned, signed by another key, for another app, or offers the same or an older version is refused
/// with an <see cref="UpdateException"/>; so is a download whose size or SHA-256 differs from the manifest (the file is deleted). Downloads go to a temp file that is resumed
/// with a range request after an interruption. A failed install leaves the running version in place.
/// </para>
/// <para>
/// Calls may be made from any thread, one operation at a time (a second call while one runs throws <see cref="UpdateError.WrongState"/>).
/// <see cref="StateChanged"/> is raised on the thread that made progress, so a UI marshals it as it does any event. Where the installation is
/// managed by something else, <see cref="ManagedBy"/> says by what and <see cref="CheckAsync"/> still works, but <see cref="ApplyAsync"/> throws <see cref="UpdateError.ManagedElsewhere"/>.
/// </para>
/// </remarks>
public sealed class AppUpdater : IDisposable
{
    private readonly object _gate = new();
    private readonly AppUpdaterOptions _o;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _folder;
    private readonly IUpdateApplier _applier;
    private UpdateState _state;
    private UpdateRelease? _release;
    private UpdateFile? _file;
    private Uri? _fileUrl;
    private string? _downloaded;
    private double _progress;
    private UpdateException? _error;
    private Timer? _timer;
    private bool _busy;

    /// <summary>Creates an updater from the build's settings.</summary>
    /// <exception cref="InvalidOperationException">The app was built without an update address and none was given.</exception>
    public AppUpdater() : this(new AppUpdaterOptions())
    {
    }

    /// <summary>Creates an updater.</summary>
    /// <param name="options">Overrides for what the build wrote into the app.</param>
    /// <exception cref="InvalidOperationException">There is no manifest address in <paramref name="options"/> or the build.</exception>
    public AppUpdater(AppUpdaterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _o = options;
        ManifestUrl = options.ManifestUrl ?? AppContext.GetData("OneApp.Update.Url") as string
            ?? throw new InvalidOperationException("No update address: set <OneAppUpdateUrl> in the project or AppUpdaterOptions.ManifestUrl.");
        PublicKey = options.PublicKey ?? AppContext.GetData("OneApp.Update.PublicKey") as string;
        CurrentVersion = options.CurrentVersion ?? AppContext.GetData("OneApp.Version") as string ?? "1.0.0";
        if (!UpdateVersion.TryParse(CurrentVersion, out _))
        {
            throw new InvalidOperationException($"'{CurrentVersion}' is not a version. Set <OneAppVersion> to dotted numbers such as 1.2.3.");
        }

        AppId = options.AppId ?? AppContext.GetData("OneApp.Update.AppId") as string ?? "";
        _http = options.HttpClient ?? AppNetwork.CreateClient(TimeSpan.FromMinutes(10));
        _ownsHttp = options.HttpClient is null;
        _folder = options.DownloadFolder ?? Path.Combine(Path.GetTempPath(), "oneapp-update-" + SafeName(AppId.Length > 0 ? AppId : "app"));
        _applier = options.Applier ?? UpdateAppliers.ForThisProcess();
    }

    /// <summary>Raised after every change of <see cref="State"/> or <see cref="Progress"/>, on the thread that made it.</summary>
    public event Action? StateChanged;

    /// <summary>The manifest's address.</summary>
    public string ManifestUrl { get; }

    /// <summary>The public key (SubjectPublicKeyInfo, base64) manifests must be signed with, or null when the app has none.</summary>
    public string? PublicKey { get; }

    /// <summary>The version this process is.</summary>
    public string CurrentVersion { get; }

    /// <summary>The app id a manifest must name; empty accepts any.</summary>
    public string AppId { get; }

    /// <summary>The current step.</summary>
    public UpdateState State { get { lock (_gate) { return _state; } } }

    /// <summary>The release on offer while <see cref="State"/> is Available, Downloading, Ready or Applying; else null.</summary>
    public UpdateInfo? Available
    {
        get
        {
            lock (_gate)
            {
                return _release is { } r && _file is { } f && _state is UpdateState.Available or UpdateState.Downloading or UpdateState.Ready or UpdateState.Applying
                    ? new UpdateInfo(r.Version, r.Notes, f.Size, r.Published) : null;
            }
        }
    }

    /// <summary>The download's progress from 0 to 1.</summary>
    public double Progress { get { lock (_gate) { return _progress; } } }

    /// <summary>Why the last step failed, or null.</summary>
    public UpdateException? LastError { get { lock (_gate) { return _error; } } }

    /// <summary>How this installation is updated.</summary>
    public InstallKind Kind => _applier.Kind;

    /// <summary>What updates this installation when the app cannot (for example "apt, with the newer .deb"); null when the app can.</summary>
    public string? ManagedBy => _applier.ManagedBy;

    /// <summary>Fetches the manifest, verifies it and says whether a newer version is on offer.</summary>
    /// <param name="cancellationToken">Cancels the fetch.</param>
    /// <returns>The offered release, or null when this version is the newest.</returns>
    /// <exception cref="UpdateException">Network, BadManifest, BadSignature, NoPublicKey, WrongApp, Downgrade (the manifest is older than the running version), BelowMinimum, NoFileForThisSystem or WrongState.</exception>
    public async Task<UpdateInfo?> CheckAsync(CancellationToken cancellationToken = default)
    {
        Begin(UpdateState.Checking, UpdateState.Idle, UpdateState.UpToDate, UpdateState.Available, UpdateState.Failed, UpdateState.Ready);
        try
        {
            byte[] bytes;
            Uri manifestUri;
            try
            {
                manifestUri = new Uri(ManifestUrl, UriKind.Absolute);
                using var response = await _http.GetAsync(manifestUri, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or UriFormatException or TaskCanceledException or IOException && !cancellationToken.IsCancellationRequested)
            {
                throw new UpdateException(UpdateError.Network, "The update manifest could not be fetched: " + e.Message, e);
            }

            var release = UpdateManifest.Verify(bytes, PublicKey);
            if (AppId.Length > 0 && !string.Equals(release.App, AppId, StringComparison.Ordinal))
            {
                throw new UpdateException(UpdateError.WrongApp, $"The manifest is for '{release.App}', not '{AppId}'.");
            }

            var cmp = UpdateVersion.Compare(release.Version, CurrentVersion);
            if (cmp < 0)
            {
                throw new UpdateException(UpdateError.Downgrade, $"The manifest offers {release.Version}, older than the running {CurrentVersion}; it was refused.");
            }

            if (cmp == 0)
            {
                Set(UpdateState.UpToDate, null, null, null);
                return null;
            }

            if (release.MinimumVersion is { } min && UpdateVersion.Compare(CurrentVersion, min) < 0)
            {
                throw new UpdateException(UpdateError.BelowMinimum, $"Version {release.Version} needs at least {min} installed first; this is {CurrentVersion}. Install the newer version by hand.");
            }

            var file = release.Files.FirstOrDefault(f => string.Equals(f.Target, _applier.Target, StringComparison.Ordinal) && string.Equals(f.Arch, _applier.Arch, StringComparison.Ordinal))
                // An installation that something else updates applies none of the files, and still hears that there is a newer version.
                ?? (_applier.ManagedBy is null ? null : release.Files.FirstOrDefault(f => string.Equals(f.Arch, _applier.Arch, StringComparison.Ordinal)) ?? (release.Files.Count > 0 ? release.Files[0] : null))
                ?? throw new UpdateException(UpdateError.NoFileForThisSystem, $"The manifest has no '{_applier.Target}' file for {_applier.Arch}.");
            var url = new Uri(manifestUri, file.Url);
            if (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeFile)
            {
                throw new UpdateException(UpdateError.BadManifest, $"The download address '{file.Url}' is not http, https or file.");
            }

            Set(UpdateState.Available, release, file, url);
            return new UpdateInfo(release.Version, release.Notes, file.Size, release.Published);
        }
        catch (UpdateException e)
        {
            Fail(e);
            throw;
        }
        finally
        {
            End();
        }
    }

    /// <summary>Downloads the offered version to a temp file and checks its size and SHA-256. A partial file from an earlier try is continued.</summary>
    /// <param name="progress">Called with 0 to 1 as bytes arrive.</param>
    /// <param name="cancellationToken">Cancels the download; the partial file stays for the next try.</param>
    /// <exception cref="UpdateException">WrongState (nothing on offer), DownloadFailed, DownloadMismatch, or ManagedElsewhere where something else
    /// updates this installation and the release has no file for it.</exception>
    public async Task DownloadAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        UpdateFile file;
        Uri url;
        lock (_gate)
        {
            if (_state is not (UpdateState.Available or UpdateState.Failed or UpdateState.Ready) || _file is null || _fileUrl is null)
            {
                throw new UpdateException(UpdateError.WrongState, "There is nothing to download: call CheckAsync and find a newer version first.");
            }

            (file, url) = (_file, _fileUrl);
        }

        if (_applier.ManagedBy is { } by && !string.Equals(file.Target, _applier.Target, StringComparison.Ordinal))
        {
            throw new UpdateException(UpdateError.ManagedElsewhere, $"Updates for this installation are managed by {by}; the release has no file for it to download.");
        }

        Begin(UpdateState.Downloading, UpdateState.Available, UpdateState.Failed, UpdateState.Ready);
        var part = Path.Combine(_folder, SafeName(file.Sha256) + ".part");
        try
        {
            Directory.CreateDirectory(_folder);
            var have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > file.Size)
            {
                File.Delete(part);
                have = 0;
            }

            if (have < file.Size)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                if (have > 0)
                {
                    request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
                }

                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                // What the server says the whole file is: a resumed answer's own length is only the rest.
                var declared = response.Content.Headers.ContentRange?.Length
                    ?? (response.StatusCode == System.Net.HttpStatusCode.OK ? response.Content.Headers.ContentLength : null);
                if (declared is { } total && total != file.Size)
                {
                    File.Delete(part);
                    throw SizeMismatch(total.ToString(CultureInfo.InvariantCulture) + " bytes", file);
                }

                // A server that ignores the range sends the whole file with 200: start over rather than appending to it.
                var resumed = have > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent;
                await using var src = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                var done = resumed ? have : 0;
                var tooLong = false;
                await using var dst = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);
                var buffer = new byte[81920];
                int n;
                while ((n = await src.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    done = checked(done + n);
                    if (done > file.Size)
                    {
                        tooLong = true;
                        break;
                    }

                    await dst.WriteAsync(buffer.AsMemory(0, n), cancellationToken).ConfigureAwait(false);
                    var p = file.Size == 0 ? 1 : (double)done / file.Size;
                    lock (_gate)
                    {
                        _progress = p;
                    }

                    progress?.Report(p);
                    StateChanged?.Invoke();
                }

                if (tooLong)
                {
                    await dst.DisposeAsync().ConfigureAwait(false);
                    File.Delete(part);
                    throw SizeMismatch("longer", file);
                }
            }

            var length = new FileInfo(part).Length;
            if (length < file.Size)
            {
                // The connection ended early: keep what arrived, the next try asks for the rest.
                throw new UpdateException(UpdateError.DownloadFailed, $"The download stopped at {length.ToString(CultureInfo.InvariantCulture)} of {file.Size.ToString(CultureInfo.InvariantCulture)} bytes; try again to continue it.");
            }

            string actual;
            await using (var check = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // The platform layer's hash: the runtime's cryptography ends an Android app's process.
                using var hash = PlatformCrypto.CreateHash(PlatformHashAlgorithm.Sha256);
                var buffer = new byte[81920];
                int read;
                while ((read = await check.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    hash.Append(buffer.AsSpan(0, read));
                }

                actual = Convert.ToHexStringLower(hash.Finish());
            }

            if (length != file.Size || actual != file.Sha256)
            {
                File.Delete(part);
                throw length != file.Size
                    ? SizeMismatch(length.ToString(CultureInfo.InvariantCulture) + " bytes", file)
                    : new UpdateException(UpdateError.DownloadMismatch, "The download's SHA-256 differs from the manifest's. It was deleted.");
            }

            var ready = Path.Combine(_folder, SafeName(file.Sha256) + ".ready" + Path.GetExtension(url.AbsolutePath));
            File.Move(part, ready, overwrite: true);
            lock (_gate)
            {
                _downloaded = ready;
                _progress = 1;
            }

            Set(UpdateState.Ready, _release, _file, _fileUrl);
        }
        catch (UpdateException e)
        {
            Fail(e);
            throw;
        }
        catch (Exception e) when ((e is HttpRequestException || e is IOException || e is UnauthorizedAccessException || e is TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            var ue = new UpdateException(UpdateError.DownloadFailed, "The download failed: " + e.Message, e);
            Fail(ue);
            throw ue;
        }
        finally
        {
            End();
        }
    }

    /// <summary>Installs the downloaded version and restarts the app into it.</summary>
    /// <param name="cancellationToken">Cancels before the files are replaced.</param>
    /// <returns>When the new version is installed and its start is arranged; the app then exits (see <see cref="AppUpdaterOptions.Exit"/>).</returns>
    /// <exception cref="UpdateException">WrongState, ManagedElsewhere, InstallRefused or ApplyFailed. The running version stays installed.</exception>
    public async Task ApplyAsync(CancellationToken cancellationToken = default)
    {
        if (_applier.ManagedBy is { } by)
        {
            var me = new UpdateException(UpdateError.ManagedElsewhere, $"Updates for this installation are managed by {by}.");
            Fail(me);
            throw me;
        }

        string file;
        lock (_gate)
        {
            file = _state == UpdateState.Ready && _downloaded is { } d && File.Exists(d) ? d : throw new UpdateException(UpdateError.WrongState, "No downloaded update is ready: call DownloadAsync first.");
        }

        Begin(UpdateState.Applying, UpdateState.Ready);
        try
        {
            await _applier.ApplyAsync(file, _release!.Version, _o.Exit ?? (() => Environment.Exit(0)), cancellationToken).ConfigureAwait(false);
        }
        catch (UpdateException e)
        {
            Fail(e);
            throw;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            var ue = new UpdateException(UpdateError.ApplyFailed, "The update could not be installed; the running version is unchanged: " + e.Message, e);
            Fail(ue);
            throw ue;
        }
        finally
        {
            End();
        }
    }

    /// <summary>Checks now and then every <paramref name="every"/>; a failed check leaves <see cref="LastError"/> and tries again at the next time.</summary>
    /// <param name="every">The interval (at least one minute).</param>
    /// <param name="checkNow">Whether to check once immediately.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="every"/> is under a minute.</exception>
    public void ScheduleChecks(TimeSpan every, bool checkNow = true)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(every, TimeSpan.FromMinutes(1));
        _timer?.Dispose();
        _timer = new Timer(_ => _ = TryCheckAsync(), null, checkNow ? TimeSpan.Zero : every, every);
    }

    private async Task TryCheckAsync()
    {
        try
        {
            if (State is UpdateState.Downloading or UpdateState.Applying or UpdateState.Ready or UpdateState.Checking)
            {
                return;
            }

            await CheckAsync().ConfigureAwait(false);
        }
        catch (UpdateException)
        {
            // The error is kept in LastError and State; the schedule goes on.
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _timer?.Dispose();
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private static UpdateException SizeMismatch(string got, UpdateFile file) =>
        new(UpdateError.DownloadMismatch, $"The download is {got}, the manifest says {file.Size.ToString(CultureInfo.InvariantCulture)} bytes. It was deleted.");

    private void Begin(UpdateState next, params UpdateState[] allowed)
    {
        lock (_gate)
        {
            if (_busy || Array.IndexOf(allowed, _state) < 0)
            {
                throw new UpdateException(UpdateError.WrongState, $"That cannot be done now: the updater is {_state}{(_busy ? " and busy" : "")}.");
            }

            _busy = true;
            _state = next;
            _progress = next == UpdateState.Downloading ? 0 : _progress;
            _error = null;
        }

        StateChanged?.Invoke();
    }

    private void End()
    {
        lock (_gate)
        {
            _busy = false;
        }
    }

    private void Set(UpdateState state, UpdateRelease? release, UpdateFile? file, Uri? url)
    {
        lock (_gate)
        {
            _state = state;
            _release = release;
            _file = file;
            _fileUrl = url;
            _error = null;
        }

        StateChanged?.Invoke();
    }

    private void Fail(UpdateException e)
    {
        lock (_gate)
        {
            _state = UpdateState.Failed;
            _error = e;
        }

        StateChanged?.Invoke();
    }

    internal static string SafeName(string s) => new(s.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_').ToArray());
}

/// <summary>Settings for an <see cref="AppUpdater"/>. Everything is optional: what the build wrote into the app is used for what is left out.</summary>
public sealed class AppUpdaterOptions
{
    /// <summary>The manifest's address (<c>OneAppUpdateUrl</c> in the project).</summary>
    public string? ManifestUrl { get; set; }

    /// <summary>The public key, SubjectPublicKeyInfo in base64 (<c>OneAppUpdateKey</c> in the project).</summary>
    public string? PublicKey { get; set; }

    /// <summary>The running version (<c>OneAppVersion</c> in the project).</summary>
    public string? CurrentVersion { get; set; }

    /// <summary>The app id the manifest must name (<c>OneAppId</c>); null accepts any.</summary>
    public string? AppId { get; set; }

    /// <summary>The client to fetch with; null makes one through <see cref="AppNetwork.CreateClient"/>. The caller disposes one it passes.</summary>
    public HttpClient? HttpClient { get; set; }

    /// <summary>Where downloads are kept; null uses a folder in the system's temp folder.</summary>
    public string? DownloadFolder { get; set; }

    /// <summary>Called when the new version is installed and the app should quit so it can start; null exits the process. <see cref="AppHost"/> sets it to a clean quit.</summary>
    public Action? Exit { get; set; }

    internal IUpdateApplier? Applier { get; set; }
}
