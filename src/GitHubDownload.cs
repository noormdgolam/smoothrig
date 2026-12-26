using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace SmoothRig
{
    internal class GitHubReleaseAsset
    {
        public string Name;
        public string Url;
        public long Size;
        public string Sha256;
    }

    internal static class GitHubDownload
    {
        static readonly Regex DigestRegex = new Regex(@"^sha256:([0-9a-fA-F]{64})$", RegexOptions.CultureInvariant);
        static readonly Regex Hex64Regex = new Regex(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

        static void EnableTls12()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        }

        internal static GitHubReleaseAsset GetLatestAsset(string repo, string assetName, CancellationToken ct)
        {
            string json = FetchLatestReleaseJson(repo, ct);
            return ParseReleaseAsset(json, assetName);
        }

        internal static string FetchLatestReleaseJson(string repo, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(repo) || repo.IndexOf('/') <= 0)
                throw new ArgumentException("Invalid GitHub repository.");

            ct.ThrowIfCancellationRequested();
            EnableTls12();

            string apiUrl = "https://api.github.com/repos/" + repo.Trim('/') + "/releases/latest";
            var req = (HttpWebRequest)WebRequest.Create(apiUrl);
            req.Method = "GET";
            req.UserAgent = App.Id;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;

            using (ct.Register(delegate { try { req.Abort(); } catch { } }))
            {
                try
                {
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var stream = resp.GetResponseStream())
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                }
                catch (WebException ex)
                {
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    string detail = ex.Message;
                    var httpResp = ex.Response as HttpWebResponse;
                    if (httpResp != null)
                        detail = "HTTP " + (int)httpResp.StatusCode + " " + httpResp.StatusDescription;
                    throw new IOException("Could not query GitHub release: " + detail, ex);
                }
            }
        }

        internal static GitHubReleaseAsset ParseReleaseAsset(string json, string assetName)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Release JSON is empty.");
            if (string.IsNullOrWhiteSpace(assetName))
                throw new ArgumentException("Asset name is required.");

            var serializer = new JavaScriptSerializer();
            var root = serializer.DeserializeObject(json) as IDictionary<string, object>;
            if (root == null)
                throw new InvalidDataException("Release JSON must be an object.");

            object assetsObj;
            if (!root.TryGetValue("assets", out assetsObj) || assetsObj == null)
                throw new InvalidDataException("Release JSON does not contain an assets list.");

            var assets = assetsObj as IEnumerable;
            if (assets == null || assetsObj is string || assetsObj is IDictionary<string, object>)
                throw new InvalidDataException("Release assets list is malformed.");

            IDictionary<string, object> match = null;
            foreach (object item in assets)
            {
                var d = item as IDictionary<string, object>;
                if (d == null) continue;
                string name = GetString(d, "name");
                if (string.Equals(name, assetName, StringComparison.Ordinal))
                {
                    match = d;
                    break;
                }
            }

            if (match == null)
                throw new InvalidDataException("Release asset '" + assetName + "' was not found.");

            string url = GetString(match, "browser_download_url");
            Uri uri;
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri))
                throw new InvalidDataException("Asset download URL is missing or invalid.");
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Asset download URL must use HTTPS.");
            if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Asset download URL host must be github.com.");

            long size = GetLong(match, "size");
            if (size <= 0)
                throw new InvalidDataException("Asset size is missing or invalid.");

            string digest = GetString(match, "digest");
            if (string.IsNullOrWhiteSpace(digest))
                throw new InvalidDataException("Asset SHA-256 digest is missing.");
            Match dm = DigestRegex.Match(digest.Trim());
            if (!dm.Success)
                throw new InvalidDataException("Asset SHA-256 digest is malformed.");

            return new GitHubReleaseAsset
            {
                Name = assetName,
                Url = uri.AbsoluteUri,
                Size = size,
                Sha256 = dm.Groups[1].Value.ToLowerInvariant()
            };
        }

        internal static void DownloadAsset(GitHubReleaseAsset asset, string targetPath, Action<long, long> onProgress, CancellationToken ct)
        {
            if (asset == null) throw new ArgumentNullException("asset");
            if (string.IsNullOrWhiteSpace(targetPath)) throw new ArgumentException("Target path is required.");
            if (asset.Size <= 0) throw new InvalidDataException("Expected asset size is invalid.");
            if (string.IsNullOrWhiteSpace(asset.Sha256) || !Hex64Regex.IsMatch(asset.Sha256))
                throw new InvalidDataException("Expected SHA-256 digest is invalid.");

            Uri uri;
            if (!Uri.TryCreate(asset.Url, UriKind.Absolute, out uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Download URL must be an HTTPS github.com URL.");

            ct.ThrowIfCancellationRequested();
            EnableTls12();

            string dir = Path.GetDirectoryName(targetPath);
            bool dirExisted = string.IsNullOrEmpty(dir) || Directory.Exists(dir);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string partPath = targetPath + ".part";
            TryDelete(partPath);

            var req = (HttpWebRequest)WebRequest.Create(uri);
            req.Method = "GET";
            req.UserAgent = App.Id;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;

            try
            {
                using (ct.Register(delegate { try { req.Abort(); } catch { } }))
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.ResponseUri == null || !string.Equals(resp.ResponseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Download redirected to a non-HTTPS URL.");

                    using (Stream input = resp.GetResponseStream())
                    using (var output = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buffer = new byte[65536];
                        long totalRead = 0;
                        long lastReported = 0;
                        long totalExpected = resp.ContentLength > 0 ? resp.ContentLength : asset.Size;
                        if (onProgress != null) onProgress(0, totalExpected);

                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            ct.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, read);
                            totalRead += read;
                            if (onProgress != null && (totalRead - lastReported >= 262144 || totalRead == totalExpected))
                            {
                                lastReported = totalRead;
                                onProgress(totalRead, totalExpected);
                            }
                        }
                        if (onProgress != null && totalRead != lastReported)
                            onProgress(totalRead, totalExpected);
                    }
                }

                ct.ThrowIfCancellationRequested();

                var fi = new FileInfo(partPath);
                if (fi.Length != asset.Size)
                    throw new InvalidDataException("Downloaded file size (" + fi.Length + " bytes) does not match expected size (" + asset.Size + " bytes).");

                string actualSha = ComputeSha256(partPath);
                if (!string.Equals(actualSha, asset.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 verification failed: expected " + asset.Sha256 + ", got " + actualSha + ".");

                ct.ThrowIfCancellationRequested();

                if (File.Exists(targetPath))
                    File.Replace(partPath, targetPath, null);
                else
                    File.Move(partPath, targetPath);
            }
            catch (WebException ex)
            {
                CleanupFailedDownload(partPath, dir, dirExisted);
                if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                throw new IOException("Download failed: " + ex.Message, ex);
            }
            catch
            {
                CleanupFailedDownload(partPath, dir, dirExisted);
                throw;
            }
        }

        internal static string ComputeSha256(string filePath)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] hash = sha.ComputeHash(fs);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        internal static bool VerifySha256(string filePath, string expectedDigest)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            if (string.IsNullOrWhiteSpace(expectedDigest)) return false;

            string trimmed = expectedDigest.Trim();
            string expectedHex;
            if (trimmed.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                expectedHex = trimmed.Substring(7);
            else
                expectedHex = trimmed;

            if (!Hex64Regex.IsMatch(expectedHex)) return false;
            string actual = ComputeSha256(filePath);
            return string.Equals(actual, expectedHex, StringComparison.OrdinalIgnoreCase);
        }

        static void CleanupFailedDownload(string partPath, string dir, bool dirExisted)
        {
            TryDelete(partPath);
            if (!dirExisted && !string.IsNullOrEmpty(dir))
            {
                try
                {
                    if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0)
                        Directory.Delete(dir);
                }
                catch { }
            }
        }

        static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        static string GetString(IDictionary<string, object> dict, string key)
        {
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            return val as string;
        }

        static long GetLong(IDictionary<string, object> dict, string key)
        {
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return -1;
            if (val is int) return (int)val;
            if (val is long) return (long)val;
            if (val is decimal) return (long)(decimal)val;
            if (val is double) return (long)(double)val;
            long parsed;
            return long.TryParse(Convert.ToString(val), out parsed) ? parsed : -1;
        }
    }
}
