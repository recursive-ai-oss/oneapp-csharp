using OneApp;
using OneRender.Interaction;

namespace NetworkSample;

/// <summary>
/// A page with a picture from an https address and two requests made from C#, one over https and one over http, each shown on the page.
/// It is what an app does first on a phone: this shows that none of it can bring the process down.
/// </summary>
public static class Program
{
    private const string Secure = "https://www.gstatic.com/generate_204";
    private const string Plain = "http://connectivitycheck.gstatic.com/generate_204";

    /// <summary>Runs the window until it closes. The same method is the entry on Android and iOS.</summary>
    public static int Main(string[] args)
    {
        AppHost? host = null;
        InteractivePage? current = null;

        void Show(string id, string text)
        {
            // Also kept in a file, for runs where the picture of the screen is not at hand.
            try
            {
                File.AppendAllText(Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? Path.GetTempPath(), "network-sample.txt"), text + "\n");
            }
            catch (IOException)
            {
            }

            // The page is made again when the window changes size: look the element up each time.
            host!.Post(() =>
            {
                if (current is not null)
                {
                    current.SetTextContent(current.FindElement(id), text);
                }
            });
        }

#if !PDF_ONLY
        async Task Request(string id, string label, string url)
        {
            try
            {
#if RAW_HTTPCLIENT
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
#else
                using var client = AppNetwork.CreateClient(TimeSpan.FromSeconds(20));
#endif
                using var response = await client.GetAsync(url).ConfigureAwait(false);
                Show(id, $"{label} request: {(int)response.StatusCode}");
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                Show(id, $"{label} request: failed, {e.GetType().Name}: {e.Message}");
            }
        }

#endif

#if !CRYPTO_PROBE
        void ExportPdf()
        {
            // PDF export embeds fonts, which names each subset by a hash: the call must come back with a file or a typed error on a phone.
            try
            {
                var bytes = host!.MainWindow.ExportPdfBytes();
                Show("pdf", $"pdf export: {bytes.Length} bytes");
            }
            catch (Exception e) when (e is PlatformNotSupportedException or InvalidOperationException)
            {
                Show("pdf", $"pdf export: failed, {e.GetType().Name}: {e.Message}");
            }
        }

#endif

        void EncryptedPdf()
        {
            // A password-protected PDF is AES-256: saved with a password, opened again with it, and saved once more. On a phone the cipher comes from the
            // platform, since the class library's has no backing library there.
            try
            {
                var plain = host!.MainWindow.ExportPdfBytes();
                using var source = OnePdf.PdfDocument.Open(plain);
                using var locked = new MemoryStream();
                source.Save(locked, new OnePdf.PdfSaveOptions
                {
                    Encryption = OnePdf.PdfEncryptionAction.Set,
                    NewEncryption = new OnePdf.PdfEncryptionOptions { UserPassword = "open sesame", Cipher = OnePdf.PdfCipher.Aes256 },
                });
                var wrongPassword = !OnePdf.PdfDocument.TryOpen(locked.ToArray(), out _, out _, new OnePdf.PdfOpenOptions { Password = "wrong" });
                using var reopened = OnePdf.PdfDocument.Open(locked.ToArray(), new OnePdf.PdfOpenOptions { Password = "open sesame" });
                using var again = new MemoryStream();
                reopened.Save(again);
                Show("pdfenc", $"encrypted pdf: {locked.Length} bytes, wrong password refused: {wrongPassword}, reopened {reopened.PageCount} page(s), saved again {again.Length} bytes");
            }
            catch (Exception e) when (e is OnePdf.PdfException or NotSupportedException or InvalidOperationException)
            {
                Show("pdfenc", $"encrypted pdf: failed, {e.GetType().Name}: {e.Message}");
            }
        }

        void SignedPdfs()
        {
            // A phone has no X.509 classes, so the keys and certificates are plain bytes (PKCS #8 and DER) read by the PDF library itself. Each file is signed,
            // checked, changed by one byte and checked again; the chain is reported as unknown because there is no system trust store to ask. The signed
            // files are kept beside the log so another program can check them.
            var folder = Environment.GetEnvironmentVariable("HOME") ?? Path.GetTempPath();
            var lines = new List<string>();
            foreach (var (name, key, padding, hash) in new[]
            {
                ("rsa-pkcs1", "rsa", OnePdf.PdfRsaPadding.Pkcs1, System.Security.Cryptography.HashAlgorithmName.SHA256),
                ("rsa-pss", "rsa", OnePdf.PdfRsaPadding.Pss, System.Security.Cryptography.HashAlgorithmName.SHA256),
                ("ec-p256", "ec256", OnePdf.PdfRsaPadding.Pkcs1, System.Security.Cryptography.HashAlgorithmName.SHA256),
                ("ec-p384", "ec384", OnePdf.PdfRsaPadding.Pkcs1, System.Security.Cryptography.HashAlgorithmName.SHA384),
            })
            {
                try
                {
                    using var blank = OnePdf.PdfDocument.CreateEmpty();
                    blank.InsertBlankPage(0, 200, 200);
                    using var plain = new MemoryStream();
                    blank.Save(plain);
                    using var doc = OnePdf.PdfDocument.Open(plain.ToArray(), new OnePdf.PdfOpenOptions { AllowEditing = true });
                    using var signedStream = new MemoryStream();
                    doc.Sign(signedStream, OnePdf.PdfSigningCredential.FromPkcs8(Bytes($"signing.{key}.cer"), Bytes($"signing.{key}.pk8")),
                        new OnePdf.PdfSigningOptions { RsaPadding = padding, Hash = hash });
                    var signed = signedStream.ToArray();
                    File.WriteAllBytes(Path.Combine(folder, $"signed-{name}.pdf"), signed);

                    using var good = OnePdf.PdfDocument.Open(signed);
                    var check = good.VerifySignatures().Signatures[0];
                    var changed = (byte[])signed.Clone();
                    changed[Array.IndexOf(changed, (byte)'/', 40) + 1] ^= 1;
                    File.WriteAllBytes(Path.Combine(folder, $"changed-{name}.pdf"), changed);
                    string after;
                    try
                    {
                        using var bad = OnePdf.PdfDocument.Open(changed);
                        after = bad.VerifySignatures().Signatures[0].Integrity.ToString();
                    }
                    catch (OnePdf.PdfException e)
                    {
                        after = "unreadable (" + e.GetType().Name + ")";
                    }

                    lines.Add($"{name}: integrity {check.Integrity}, signature {check.SignatureCheck}, chain {check.Chain}, one byte changed: {after}");
                }
                catch (System.Security.Cryptography.CryptographicException e)
                {
                    lines.Add($"{name}: failed, {e.GetType().Name}: {e.Message}");
                }
                catch (NotSupportedException e)
                {
                    lines.Add($"{name}: {e.GetType().Name}: {e.Message}");
                }
            }

            Show("pdfsign", "signed pdf: " + string.Join(" | ", lines));
        }

        void UpdateCheck()
        {
            // A manifest signed on a desktop and a copy with one changed character: the signature is checked by the platform's ECDSA, so the first is accepted
            // and the second refused with a typed error, on a phone as anywhere.
            try
            {
                var manifest = Resource("update.json");
                var key = Resource("update.pub").Trim();
                var release = OneApp.Update.UpdateManifest.Verify(System.Text.Encoding.UTF8.GetBytes(manifest), key);
                var at = manifest.IndexOf("\"payload\": \"", StringComparison.Ordinal) + 40;
                var tampered = manifest.Remove(at, 1).Insert(at, manifest[at] == 'A' ? "B" : "A");
                string refused;
                try
                {
                    OneApp.Update.UpdateManifest.Verify(System.Text.Encoding.UTF8.GetBytes(tampered), key);
                    refused = "ACCEPTED";
                }
                catch (OneApp.Update.UpdateException e)
                {
                    refused = e.Error.ToString();
                }

                Show("update", $"update manifest: {release.Version} verified, changed copy: {refused}");
            }
            catch (Exception e) when (e is OneApp.Update.UpdateException or InvalidOperationException)
            {
                Show("update", $"update manifest: failed, {e.GetType().Name}: {e.Message}");
            }
        }

#if CRYPTO_PROBE
        void Crypto()
        {
            // What a developer might reach for first. Each is a separate line so the last one shown names the call that aborted.
            Show("pdf", "sha256: " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData([1, 2, 3]))[..8]);
            Show("https", "random: " + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4)));
        }
#endif

        var started = false;
        host = AppHost.Create(new AppOptions(Load())
        {
            Title = "Network",
            AppId = "dev.recursiveai.oneapp.network",
            Width = 420,
            Height = 800,
            Setup = page =>
            {
                current = page;
                if (!started)
                {
                    started = true;
#if !PDF_ONLY
                    _ = Task.Run(() => Request("https", "https", Secure));
                    _ = Task.Run(() => Request("http", "http", Plain));
#endif
#if CRYPTO_PROBE
                    host!.Post(Crypto);
#else
                    host!.Post(() => ExportPdf());
                    host!.Post(EncryptedPdf);
                    host!.Post(UpdateCheck);
                    host!.Post(SignedPdfs);
#endif
                }
            },
        });
        using (host)
        {
            host.Run();
        }

        return 0;
    }

    private static string Load() => Resource("Page.html");

    private static byte[] Bytes(string name)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(name)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Resource(string name)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
