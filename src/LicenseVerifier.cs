using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace SoulForgeDesktop
{
    public sealed class SoulforgeRevokedEntry
    {
        public string LicenseKeyHash { get; set; }
        public string LicenseId { get; set; }
        public string RevokedAt { get; set; }
        public string Reason { get; set; }
    }

    public sealed class SoulforgeRevokedListResult
    {
        public bool IsValid { get; set; }
        public string StatusCode { get; set; }
        public string UpdatedAt { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public List<SoulforgeRevokedEntry> Entries { get; set; }
    }

    public sealed class LicenseCheckResult
    {
        public bool IsValid { get; set; }
        public string StatusCode { get; set; }
        public string LicenseId { get; set; }
        public string Plan { get; set; }
        public string ExpiresAt { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public string LicenseKeyHash { get; set; }
        public bool FromCache { get; set; }
        public int DaysRemaining { get; set; }
        public string HwidHash { get; set; }
        public bool IsHwidBound { get; set; }
        public bool IsActivationBound { get; set; }
        public string BoundAt { get; set; }
    }

    public sealed class BindingReceiptCheckResult
    {
        public bool IsValid { get; set; }
        public string StatusCode { get; set; }
        public string BoundAt { get; set; }
        public DateTime ReceiptExpiresAtUtc { get; set; }
    }

    public static class LicenseVerifier
    {
        // Aponte para o repositorio publico de licencas do Soulforge (branch main)
        public const string SOULFORGE_LICENSES_URL = "https://raw.githubusercontent.com/Luis-Henrique-Marciniuk/soulforge-licenses-public/main";

        // Aponte para a URL base do Cloudflare Worker de ativacao unica (ex.: "https://soulforge-telemetry.<subdominio>.workers.dev").
        // Quando preenchida, cada licenca (inclusive legadas v1) trava automaticamente no 1o PC que ativar.
        public const string SOULFORGE_ACTIVATION_URL = "https://soulforge-telemetry.soulforgeluis.workers.dev";

        public const string RequiredProduct = "soulforge";
        public const string LicenseKeyFileName = "license.key";
        public const string LicenseCacheFileName = "license-cache.json";
        public const string RevokedCacheFileName = "revoked-cache.json";
        public const string BindingCacheFileName = "binding-cache.json";
        public const int OfflineCacheMaxAgeHours = 24;

        private const string LicensePayloadPrefix = "SOULFORGE-LIC-V1";
        private const string LicensePayloadPrefixV2 = "SOULFORGE-LIC-V2";
        private const string BindPayloadPrefix = "SOULFORGE-BIND-V1";
        private const string BindPayloadPrefixV2 = "SOULFORGE-BIND-V2";
        private const string HwidSeedPrefix = "SOULFORGE-HWID-V1|";
        private const string RevokedPayloadPrefix = "SOULFORGE-REV-V1";
        private const string RequiredAlg = "RS256";
        private const int RequestTimeoutSeconds = 5;

        // Chave publica RSA-2048 exclusiva do Soulforge (identica a tools/license-issuer/config/public-key.xml).
        // NUNCA armazene ou commite a chave privada neste repositorio.
        private const string EmbeddedPublicKeyXml =
            "<RSAKeyValue><Modulus>uzk5peEe57JD/qfBXynYyoF35WK0D0hHtVYxUSGicsBn341/WaQISrfKUIW8BIUSpa8mDI8Xj6NIzp3Jwfw3F5x7zIDbiOJtkYPLeFRm8fuNdGOmRA8JCIvD3UCn8sb03GbtimDBVv0Sd2T2foDjkSSCIuHYocBs74g0tOA2RZ+jiwKquCsFG9p/WbEBrs3RCT2O2KweKN2ykmTdKuYCrGyHzie1O+TfC8xO8bEk3yC0C3TcoKPhk8XMwwKR7hCSewHGwWTzmf+uc3EKCMiOxGybcBdmE+h7KjdqXzWkrwGoQX8LcjQAEpTKjwafoW4G66bReUisf81bHJeqbrQTpQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        // Chave publica RSA-2048 exclusiva dos recibos de ativacao unica do Worker.
        // Identica a %USERPROFILE%\.soulforge-desktop\issuer-keys\bind-public-key.xml.
        private const string EmbeddedBindPublicKeyXml =
            "<RSAKeyValue><Modulus>uTBxIGwuphB9bJgVSYO82FpYpov8NbCzIQ5SCcTcpu99mHqtzQmZ6wYnPSYCI9WeA4xCjgUebm4ra5wmdCPrZX55UDaIIskvhSlG6VnKbwnJMscFj5PtURplC6eTBSgPWuLSevBMivEA6tk9NNq8btKNytOS80AKILtw5XIufDCcwMUCpo59haNEpZr9bWhLj1U/go2ZPEgfRuMJeejTSHxXkAsEpYBLsh4yFkZOBbbPTlwSe/Z8FsHrfiYoAmLvt8PYk6AxxNL7Q+LtZl2rmmMQYIvPtuRHuQaGkQ1z8Fl0SCYLmkb8oPjELSXQd8X5ewqhry1f8W32P6b9P6soNQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        private static readonly Regex Sha256HexRegex =
            new Regex("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

        private static readonly Regex MachineIdRegex =
            new Regex("^SFM-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$", RegexOptions.Compiled);

        private static string _cachedMachineId;

        private static readonly HashSet<string> AllowedLicenseKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "schemaVersion",
            "product",
            "licenseId",
            "plan",
            "issuedAt",
            "expiresAt",
            "status",
            "licenseKeyHash",
            "hwidHash",
            "alg",
            "signature"
        };

        private static readonly HashSet<string> AllowedRevokedRootKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "schemaVersion",
            "product",
            "updatedAt",
            "revoked",
            "alg",
            "signature"
        };

        private static readonly HashSet<string> AllowedRevokedEntryKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "licenseKeyHash",
            "licenseId",
            "revokedAt",
            "reason"
        };

        private static readonly HttpClient Http = CreateHttpClient();

        private sealed class HttpFetchResult
        {
            public bool ReachedServer;
            public HttpStatusCode StatusCode;
            public string Body;
        }

        private static HttpClient CreateHttpClient()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.UseCookies = false;
            handler.AllowAutoRedirect = true;

            HttpClient client = new HttpClient(handler, true);
            client.Timeout = TimeSpan.FromSeconds(RequestTimeoutSeconds);
            client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
            {
                NoCache = true,
                NoStore = true,
                MustRevalidate = true
            };
            client.DefaultRequestHeaders.Pragma.ParseAdd("no-cache");
            return client;
        }

        public static string PublicKeyXml
        {
            get { return EmbeddedPublicKeyXml; }
        }

        public static string BindPublicKeyXml
        {
            get { return EmbeddedBindPublicKeyXml; }
        }

        public static string GetLicenseKeyPath(string profile)
        {
            return Path.Combine(ProfileManager.GetProfileDataDir(profile), LicenseKeyFileName);
        }

        public static string GetLicenseCachePath(string profile)
        {
            return Path.Combine(ProfileManager.GetProfileDataDir(profile), LicenseCacheFileName);
        }

        public static string GetRevokedCachePath(string profile)
        {
            return Path.Combine(ProfileManager.GetProfileDataDir(profile), RevokedCacheFileName);
        }

        public static string GetBindingCachePath(string profile)
        {
            return Path.Combine(ProfileManager.GetProfileDataDir(profile), BindingCacheFileName);
        }

        public static string NormalizeLicenseKey(string rawKey)
        {
            if (string.IsNullOrEmpty(rawKey))
            {
                return string.Empty;
            }
            return rawKey.Trim().ToUpperInvariant();
        }

        public static string NormalizeMachineId(string rawId)
        {
            if (string.IsNullOrEmpty(rawId))
            {
                return string.Empty;
            }
            return rawId.Trim().ToUpperInvariant();
        }

        public static bool IsValidMachineId(string rawId)
        {
            string norm = NormalizeMachineId(rawId);
            return !string.IsNullOrEmpty(norm) && MachineIdRegex.IsMatch(norm);
        }

        private static string ReadMachineGuid()
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey sub = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    if (sub != null)
                    {
                        string val = Convert.ToString(sub.GetValue("MachineGuid"));
                        if (!string.IsNullOrWhiteSpace(val)) return val.Trim();
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (RegistryKey sub = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    if (sub != null)
                    {
                        string val = Convert.ToString(sub.GetValue("MachineGuid"));
                        if (!string.IsNullOrWhiteSpace(val)) return val.Trim();
                    }
                }
            }
            catch { }

            string host = Environment.MachineName ?? "UNKNOWN";
            string domain = Environment.UserDomainName ?? string.Empty;
            return host + "|" + domain;
        }

        public static string GetMachineId()
        {
            if (!string.IsNullOrEmpty(_cachedMachineId))
            {
                return _cachedMachineId;
            }
            string raw = ReadMachineGuid().Trim().ToLowerInvariant();
            string hex = ComputeSha256Hex(HwidSeedPrefix + raw).ToUpperInvariant();
            string formatted = "SFM-" + hex.Substring(0, 4) + "-" + hex.Substring(4, 4) + "-" + hex.Substring(8, 4);
            _cachedMachineId = formatted;
            return formatted;
        }

        public static string ComputeHwidHash(string machineId)
        {
            string norm = NormalizeMachineId(machineId);
            if (string.IsNullOrEmpty(norm))
            {
                return string.Empty;
            }
            return ComputeSha256Hex(norm);
        }

        public static string GetMachineHwidHash()
        {
            return ComputeHwidHash(GetMachineId());
        }

        public static string ComputeProfileHash(string profile)
        {
            string clean = Program.SanitizeProfileName(profile).ToLowerInvariant();
            return ComputeSha256Hex(clean);
        }

        public static string ComputeSha256Hex(string input)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(input ?? string.Empty);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        public static string LoadProfileLicenseKey(string profile)
        {
            try
            {
                string path = GetLicenseKeyPath(profile);
                if (!File.Exists(path))
                {
                    return string.Empty;
                }
                return NormalizeLicenseKey(File.ReadAllText(path, Encoding.UTF8));
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool SaveProfileLicenseKey(string profile, string rawKey)
        {
            try
            {
                string normalized = NormalizeLicenseKey(rawKey);
                string path = GetLicenseKeyPath(profile);
                if (string.IsNullOrEmpty(normalized))
                {
                    TryDeleteFile(path);
                    TryDeleteFile(GetLicenseCachePath(profile));
                    TryDeleteFile(GetBindingCachePath(profile));
                    return true;
                }
                WriteFileAtomic(path, normalized + "\n");
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string BuildCanonicalLicensePayload(
            string product,
            string licenseId,
            string plan,
            string issuedAt,
            string expiresAt,
            string status,
            string licenseKeyHashLower)
        {
            return string.Join("|", new string[]
            {
                LicensePayloadPrefix,
                (product ?? string.Empty).Trim().ToLowerInvariant(),
                (licenseId ?? string.Empty).Trim(),
                (plan ?? string.Empty).Trim().ToLowerInvariant(),
                (issuedAt ?? string.Empty).Trim(),
                (expiresAt ?? string.Empty).Trim(),
                (status ?? string.Empty).Trim().ToLowerInvariant(),
                (licenseKeyHashLower ?? string.Empty).Trim().ToLowerInvariant()
            });
        }

        public static string BuildCanonicalLicensePayloadV2(
            string product,
            string licenseId,
            string plan,
            string issuedAt,
            string expiresAt,
            string status,
            string licenseKeyHashLower,
            string hwidHashLower)
        {
            return string.Join("|", new string[]
            {
                LicensePayloadPrefixV2,
                (product ?? string.Empty).Trim().ToLowerInvariant(),
                (licenseId ?? string.Empty).Trim(),
                (plan ?? string.Empty).Trim().ToLowerInvariant(),
                (issuedAt ?? string.Empty).Trim(),
                (expiresAt ?? string.Empty).Trim(),
                (status ?? string.Empty).Trim().ToLowerInvariant(),
                (licenseKeyHashLower ?? string.Empty).Trim().ToLowerInvariant(),
                (hwidHashLower ?? string.Empty).Trim().ToLowerInvariant()
            });
        }

        public static string BuildCanonicalBindPayload(
            string product,
            string licenseKeyHashLower,
            string hwidHashLower,
            string boundAt,
            string receiptExpiresAt)
        {
            return string.Join("|", new string[]
            {
                BindPayloadPrefix,
                (product ?? string.Empty).Trim().ToLowerInvariant(),
                (licenseKeyHashLower ?? string.Empty).Trim().ToLowerInvariant(),
                (hwidHashLower ?? string.Empty).Trim().ToLowerInvariant(),
                (boundAt ?? string.Empty).Trim(),
                (receiptExpiresAt ?? string.Empty).Trim()
            });
        }

        public static string BuildCanonicalBindPayloadV2(
            string product,
            string licenseKeyHashLower,
            string hwidHashLower,
            string profileHashLower,
            string boundAt,
            string receiptExpiresAt)
        {
            return string.Join("|", new string[]
            {
                BindPayloadPrefixV2,
                (product ?? string.Empty).Trim().ToLowerInvariant(),
                (licenseKeyHashLower ?? string.Empty).Trim().ToLowerInvariant(),
                (hwidHashLower ?? string.Empty).Trim().ToLowerInvariant(),
                (profileHashLower ?? string.Empty).Trim().ToLowerInvariant(),
                (boundAt ?? string.Empty).Trim(),
                (receiptExpiresAt ?? string.Empty).Trim()
            });
        }

        public static BindingReceiptCheckResult ValidateBindingReceiptJson(
            string rawJson,
            string expectedKeyHash,
            string currentHwidHash,
            string bindPublicKeyXml,
            DateTime? nowUtcOverride)
        {
            return ValidateBindingReceiptJson(rawJson, expectedKeyHash, currentHwidHash, bindPublicKeyXml, nowUtcOverride, string.Empty);
        }

        public static BindingReceiptCheckResult ValidateBindingReceiptJson(
            string rawJson,
            string expectedKeyHash,
            string currentHwidHash,
            string bindPublicKeyXml,
            DateTime? nowUtcOverride,
            string expectedProfileHash)
        {
            if (string.IsNullOrEmpty(rawJson))
            {
                return MakeBindFail("activation_invalid");
            }
            Dictionary<string, object> root = DeserializeStrict(rawJson, 16 * 1024);
            if (root == null)
            {
                return MakeBindFail("activation_invalid");
            }

            int schemaVersion = 0;
            object svObj;
            if (root.TryGetValue("schemaVersion", out svObj) && svObj != null)
            {
                try { schemaVersion = Convert.ToInt32(svObj, CultureInfo.InvariantCulture); }
                catch { return MakeBindFail("activation_invalid"); }
            }
            if (schemaVersion != 1 && schemaVersion != 2)
            {
                return MakeBindFail("activation_invalid");
            }

            string cleanExpectedProfile = (expectedProfileHash ?? string.Empty).Trim().ToLowerInvariant();
            if (schemaVersion == 1 && !string.IsNullOrEmpty(cleanExpectedProfile))
            {
                // Reject downgrade from PC+Account (v2) to PC-only (v1)
                return MakeBindFail("activation_invalid");
            }

            string product = ReadString(root, "product").ToLowerInvariant();
            string alg = ReadString(root, "alg");
            string keyHash = ReadString(root, "licenseKeyHash").ToLowerInvariant();
            string hwidHash = ReadString(root, "hwidHash").ToLowerInvariant();
            string profileHash = ReadString(root, "profileHash").ToLowerInvariant();
            string boundAt = ReadString(root, "boundAt");
            string receiptExp = ReadString(root, "receiptExpiresAt");
            string sig = ReadString(root, "signature");

            if (!string.Equals(product, RequiredProduct, StringComparison.Ordinal) ||
                !string.Equals(alg, RequiredAlg, StringComparison.OrdinalIgnoreCase) ||
                !Sha256HexRegex.IsMatch(keyHash) ||
                !Sha256HexRegex.IsMatch(hwidHash) ||
                string.IsNullOrEmpty(boundAt) ||
                string.IsNullOrEmpty(receiptExp) ||
                string.IsNullOrEmpty(sig))
            {
                return MakeBindFail("activation_invalid");
            }

            string payload;
            if (schemaVersion == 2)
            {
                if (!Sha256HexRegex.IsMatch(profileHash))
                {
                    return MakeBindFail("activation_invalid");
                }
                payload = BuildCanonicalBindPayloadV2(product, keyHash, hwidHash, profileHash, boundAt, receiptExp);
            }
            else
            {
                payload = BuildCanonicalBindPayload(product, keyHash, hwidHash, boundAt, receiptExp);
            }

            if (!VerifyRsaSha256(payload, sig, bindPublicKeyXml))
            {
                return MakeBindFail("activation_invalid");
            }

            string cleanExpectedKey = (expectedKeyHash ?? string.Empty).Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(cleanExpectedKey) && !string.Equals(keyHash, cleanExpectedKey, StringComparison.OrdinalIgnoreCase))
            {
                return MakeBindFail("activation_invalid");
            }

            string cleanCurrentHwid = (currentHwidHash ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(cleanCurrentHwid) || !string.Equals(hwidHash, cleanCurrentHwid, StringComparison.OrdinalIgnoreCase))
            {
                return MakeBindFail("already_used");
            }

            if (schemaVersion == 2 && !string.IsNullOrEmpty(cleanExpectedProfile) &&
                !string.Equals(profileHash, cleanExpectedProfile, StringComparison.OrdinalIgnoreCase))
            {
                return MakeBindFail("already_used_account");
            }

            DateTime expUtc;
            if (!TryParseUtc(receiptExp, out expUtc))
            {
                return MakeBindFail("activation_invalid");
            }

            DateTime nowUtc = (nowUtcOverride ?? DateTime.UtcNow).ToUniversalTime();
            if (nowUtc > expUtc)
            {
                return MakeBindFail("activation_offline");
            }

            BindingReceiptCheckResult ok = new BindingReceiptCheckResult();
            ok.IsValid = true;
            ok.StatusCode = "bound";
            ok.BoundAt = boundAt;
            ok.ReceiptExpiresAtUtc = expUtc;
            return ok;
        }

        public static string BuildCanonicalRevokedPayload(
            string product,
            string updatedAt,
            List<SoulforgeRevokedEntry> sortedEntries)
        {
            List<string> parts = new List<string>();
            parts.Add(RevokedPayloadPrefix);
            parts.Add((product ?? string.Empty).Trim().ToLowerInvariant());
            parts.Add((updatedAt ?? string.Empty).Trim());
            if (sortedEntries != null)
            {
                for (int i = 0; i < sortedEntries.Count; i++)
                {
                    SoulforgeRevokedEntry e = sortedEntries[i];
                    parts.Add(
                        (e.LicenseKeyHash ?? string.Empty).ToLowerInvariant() + ":" +
                        (e.LicenseId ?? string.Empty) + ":" +
                        (e.RevokedAt ?? string.Empty) + ":" +
                        (e.Reason ?? string.Empty));
                }
            }
            return string.Join("|", parts.ToArray());
        }

        public static SoulforgeRevokedListResult ValidateRevokedJson(string rawJson, string publicKeyXml)
        {
            if (string.IsNullOrEmpty(rawJson))
            {
                return MakeRevoked(false, "invalid_json", string.Empty, DateTime.MinValue, new List<SoulforgeRevokedEntry>());
            }

            Dictionary<string, object> root = DeserializeStrict(rawJson, 512 * 1024);
            if (root == null)
            {
                return MakeRevoked(false, "invalid_json", string.Empty, DateTime.MinValue, new List<SoulforgeRevokedEntry>());
            }

            foreach (string k in root.Keys)
            {
                if (!AllowedRevokedRootKeys.Contains(k))
                {
                    return MakeRevoked(false, "extra_field", string.Empty, DateTime.MinValue, new List<SoulforgeRevokedEntry>());
                }
            }

            string product = ReadString(root, "product").ToLowerInvariant();
            if (!string.Equals(product, RequiredProduct, StringComparison.Ordinal))
            {
                return MakeRevoked(false, "wrong_product", string.Empty, DateTime.MinValue, new List<SoulforgeRevokedEntry>());
            }

            string alg = ReadString(root, "alg");
            string updatedAtStr = ReadString(root, "updatedAt");
            string sigB64 = ReadString(root, "signature");
            object revokedObj;

            if (!string.Equals(alg, RequiredAlg, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(updatedAtStr) ||
                string.IsNullOrEmpty(sigB64) ||
                !root.TryGetValue("revoked", out revokedObj) ||
                revokedObj == null ||
                revokedObj is string ||
                !(revokedObj is System.Collections.IEnumerable))
            {
                return MakeRevoked(false, "invalid_json", updatedAtStr, DateTime.MinValue, new List<SoulforgeRevokedEntry>());
            }

            DateTime updatedAtUtc;
            if (!TryParseUtc(updatedAtStr, out updatedAtUtc))
            {
                return MakeRevoked(false, "invalid_json", updatedAtStr, DateTime.MinValue, new List<SoulforgeRevokedEntry>());
            }

            List<SoulforgeRevokedEntry> entries = new List<SoulforgeRevokedEntry>();
            foreach (object item in (System.Collections.IEnumerable)revokedObj)
            {
                Dictionary<string, object> dict = item as Dictionary<string, object>;
                if (dict == null)
                {
                    return MakeRevoked(false, "invalid_json", updatedAtStr, updatedAtUtc, new List<SoulforgeRevokedEntry>());
                }
                foreach (string ek in dict.Keys)
                {
                    if (!AllowedRevokedEntryKeys.Contains(ek))
                    {
                        return MakeRevoked(false, "extra_field", updatedAtStr, updatedAtUtc, new List<SoulforgeRevokedEntry>());
                    }
                }
                string hash = ReadString(dict, "licenseKeyHash").ToLowerInvariant();
                if (!Sha256HexRegex.IsMatch(hash))
                {
                    return MakeRevoked(false, "invalid_json", updatedAtStr, updatedAtUtc, new List<SoulforgeRevokedEntry>());
                }
                SoulforgeRevokedEntry entry = new SoulforgeRevokedEntry();
                entry.LicenseKeyHash = hash;
                entry.LicenseId = ReadString(dict, "licenseId");
                entry.RevokedAt = ReadString(dict, "revokedAt");
                entry.Reason = ReadString(dict, "reason");
                entries.Add(entry);
            }

            entries.Sort(CompareRevokedEntries);
            string payload = BuildCanonicalRevokedPayload(product, updatedAtStr, entries);
            if (!VerifyRsaSha256(payload, sigB64, publicKeyXml))
            {
                return MakeRevoked(false, "invalid_signature", updatedAtStr, updatedAtUtc, new List<SoulforgeRevokedEntry>());
            }

            return MakeRevoked(true, "valid", updatedAtStr, updatedAtUtc, entries);
        }

        public static LicenseCheckResult ValidateLicenseJson(
            string rawJson,
            string expectedKeyHash,
            string publicKeyXml,
            List<SoulforgeRevokedEntry> revokedEntries,
            DateTime? nowUtcOverride)
        {
            return ValidateLicenseJson(rawJson, expectedKeyHash, publicKeyXml, revokedEntries, nowUtcOverride, GetMachineHwidHash());
        }

        public static LicenseCheckResult ValidateLicenseJson(
            string rawJson,
            string expectedKeyHash,
            string publicKeyXml,
            List<SoulforgeRevokedEntry> revokedEntries,
            DateTime? nowUtcOverride,
            string currentHwidHash)
        {
            string cleanHash = (expectedKeyHash ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(rawJson))
            {
                return MakeFail("invalid_json", cleanHash);
            }

            Dictionary<string, object> root = DeserializeStrict(rawJson, 64 * 1024);
            if (root == null)
            {
                return MakeFail("invalid_json", cleanHash);
            }

            foreach (string k in root.Keys)
            {
                if (!AllowedLicenseKeys.Contains(k))
                {
                    return MakeFail("invalid_json", cleanHash);
                }
            }

            int schemaVersion;
            object svObj;
            if (!root.TryGetValue("schemaVersion", out svObj) || svObj == null)
            {
                return MakeFail("invalid_json", cleanHash);
            }
            try
            {
                schemaVersion = Convert.ToInt32(svObj, CultureInfo.InvariantCulture);
            }
            catch
            {
                return MakeFail("invalid_json", cleanHash);
            }
            if (schemaVersion != 1 && schemaVersion != 2)
            {
                return MakeFail("invalid_json", cleanHash);
            }

            string product = ReadString(root, "product").ToLowerInvariant();
            if (!string.Equals(product, RequiredProduct, StringComparison.Ordinal))
            {
                return MakeFail("wrong_product", cleanHash);
            }

            string alg = ReadString(root, "alg");
            string licId = ReadString(root, "licenseId");
            string plan = ReadString(root, "plan").ToLowerInvariant();
            string issuedAt = ReadString(root, "issuedAt");
            string expiresAt = ReadString(root, "expiresAt");
            string status = ReadString(root, "status").ToLowerInvariant();
            string keyHash = ReadString(root, "licenseKeyHash").ToLowerInvariant();
            string hwidHash = ReadString(root, "hwidHash").ToLowerInvariant();
            string sig = ReadString(root, "signature");

            if (!string.Equals(alg, RequiredAlg, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(licId) ||
                string.IsNullOrEmpty(issuedAt) ||
                string.IsNullOrEmpty(expiresAt) ||
                string.IsNullOrEmpty(sig) ||
                !Sha256HexRegex.IsMatch(keyHash))
            {
                return MakeFail("invalid_json", cleanHash);
            }

            string payload;
            if (schemaVersion == 1)
            {
                if (!string.IsNullOrEmpty(hwidHash))
                {
                    return MakeFail("invalid_json", cleanHash);
                }
                payload = BuildCanonicalLicensePayload(product, licId, plan, issuedAt, expiresAt, status, keyHash);
            }
            else
            {
                if (!Sha256HexRegex.IsMatch(hwidHash))
                {
                    return MakeFail("invalid_json", cleanHash);
                }
                payload = BuildCanonicalLicensePayloadV2(product, licId, plan, issuedAt, expiresAt, status, keyHash, hwidHash);
            }

            if (!VerifyRsaSha256(payload, sig, publicKeyXml))
            {
                return MakeFail("invalid_signature", cleanHash);
            }

            if (!string.IsNullOrEmpty(cleanHash) && !string.Equals(keyHash, cleanHash, StringComparison.OrdinalIgnoreCase))
            {
                return MakeFail("key_mismatch", cleanHash);
            }

            if (string.Equals(status, "revoked", StringComparison.Ordinal))
            {
                return MakeFail("revoked", keyHash, licId, plan, expiresAt);
            }

            if (!string.Equals(status, "active", StringComparison.Ordinal))
            {
                return MakeFail("invalid_json", keyHash, licId, plan, expiresAt);
            }

            if (IsRevoked(licId, keyHash, revokedEntries))
            {
                return MakeFail("revoked", keyHash, licId, plan, expiresAt);
            }

            if (!string.IsNullOrEmpty(hwidHash))
            {
                string cleanCurrentHwidHash = (currentHwidHash ?? string.Empty).Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(cleanCurrentHwidHash) || !string.Equals(hwidHash, cleanCurrentHwidHash, StringComparison.OrdinalIgnoreCase))
                {
                    LicenseCheckResult mismatch = MakeFail("hwid_mismatch", keyHash, licId, plan, expiresAt);
                    mismatch.HwidHash = hwidHash;
                    mismatch.IsHwidBound = true;
                    return mismatch;
                }
            }

            DateTime expUtc;
            if (!TryParseUtc(expiresAt, out expUtc))
            {
                return MakeFail("invalid_json", keyHash, licId, plan, expiresAt);
            }

            DateTime nowUtc = (nowUtcOverride ?? DateTime.UtcNow).ToUniversalTime();
            if (nowUtc > expUtc)
            {
                LicenseCheckResult expFail = MakeFail("expired", keyHash, licId, plan, expiresAt, expUtc);
                expFail.HwidHash = hwidHash;
                expFail.IsHwidBound = !string.IsNullOrEmpty(hwidHash);
                return expFail;
            }

            int daysLeft = Math.Max(0, (int)Math.Ceiling((expUtc - nowUtc).TotalDays));
            LicenseCheckResult ok = new LicenseCheckResult();
            ok.IsValid = true;
            ok.StatusCode = "valid";
            ok.LicenseId = licId;
            ok.Plan = plan;
            ok.ExpiresAt = expiresAt;
            ok.ExpiresAtUtc = expUtc;
            ok.LicenseKeyHash = keyHash;
            ok.DaysRemaining = daysLeft;
            ok.HwidHash = hwidHash;
            ok.IsHwidBound = !string.IsNullOrEmpty(hwidHash);
            return ok;
        }

        public static async Task<LicenseCheckResult> VerifyProfileLicenseAsync(string profile)
        {
            string rawKey = LoadProfileLicenseKey(profile);
            if (string.IsNullOrEmpty(rawKey))
            {
                TryDeleteFile(GetLicenseCachePath(profile));
                return MakeFail("missing", string.Empty);
            }

            string keyHash = ComputeSha256Hex(rawKey);
            string currentHwidHash = GetMachineHwidHash();
            string baseUrl = SOULFORGE_LICENSES_URL.TrimEnd('/');

            // 1) Atualiza revoked.json assinado
            List<SoulforgeRevokedEntry> revokedEntries = LoadCachedRevoked(profile);
            HttpFetchResult revFetch = await TryGetAsync(baseUrl + "/revoked.json").ConfigureAwait(false);
            if (revFetch.ReachedServer && revFetch.StatusCode == HttpStatusCode.OK && !string.IsNullOrEmpty(revFetch.Body))
            {
                SoulforgeRevokedListResult revRes = ValidateRevokedJson(revFetch.Body, EmbeddedPublicKeyXml);
                if (revRes.IsValid)
                {
                    SaveCachedRevoked(profile, revFetch.Body);
                    revokedEntries = revRes.Entries;
                }
            }

            // 2) Busca manifesto <licenseKeyHash>.json
            LicenseCheckResult manifestRes = null;
            HttpFetchResult licFetch = await TryGetAsync(baseUrl + "/" + keyHash + ".json").ConfigureAwait(false);
            if (licFetch.ReachedServer)
            {
                if (licFetch.StatusCode == HttpStatusCode.NotFound)
                {
                    TryDeleteFile(GetLicenseCachePath(profile));
                    TryDeleteFile(GetBindingCachePath(profile));
                    return MakeFail("not_found", keyHash);
                }

                if (licFetch.StatusCode == HttpStatusCode.OK)
                {
                    LicenseCheckResult remoteRes = ValidateLicenseJson(licFetch.Body, keyHash, EmbeddedPublicKeyXml, revokedEntries, null, currentHwidHash);
                    if (remoteRes.IsValid)
                    {
                        SaveLicenseCache(profile, licFetch.Body);
                        manifestRes = remoteRes;
                    }
                    else
                    {
                        TryDeleteFile(GetLicenseCachePath(profile));
                        TryDeleteFile(GetBindingCachePath(profile));
                        return remoteRes;
                    }
                }
            }

            // 3) Offline / timeout / 5xx: aceita SOMENTE cache recente (<= 24h) criptograficamente valido
            if (manifestRes == null)
            {
                string cachePath = GetLicenseCachePath(profile);
                if (File.Exists(cachePath))
                {
                    try
                    {
                        TimeSpan age = DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath);
                        if (age <= TimeSpan.FromHours(OfflineCacheMaxAgeHours))
                        {
                            string cachedJson = File.ReadAllText(cachePath, Encoding.UTF8);
                            LicenseCheckResult cacheRes = ValidateLicenseJson(cachedJson, keyHash, EmbeddedPublicKeyXml, revokedEntries, null, currentHwidHash);
                            if (cacheRes.IsValid)
                            {
                                cacheRes.FromCache = true;
                                manifestRes = cacheRes;
                            }
                        }
                        if (manifestRes == null) TryDeleteFile(cachePath);
                    }
                    catch
                    {
                        TryDeleteFile(cachePath);
                    }
                }
            }

            if (manifestRes == null)
            {
                // Fail-closed
                return MakeFail("offline_no_cache", keyHash);
            }

            // 4) Ativacao unica automatica (trava silenciosa por PC + Conta via Worker)
            string activationBase = (SOULFORGE_ACTIVATION_URL ?? string.Empty).Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(activationBase))
            {
                return manifestRes;
            }

            string cleanProfile = Program.SanitizeProfileName(profile);
            string currentProfileHash = ComputeProfileHash(cleanProfile);

            JavaScriptSerializer ser = new JavaScriptSerializer();
            string reqBody = ser.Serialize(new Dictionary<string, object>
            {
                { "licenseKeyHash", keyHash },
                { "hwidHash", currentHwidHash },
                { "profileHash", currentProfileHash },
                { "profile", cleanProfile },
                { "licenseId", manifestRes.LicenseId ?? string.Empty },
                { "appVersion", GeneratedVersion.AppVersion ?? string.Empty }
            });

            HttpFetchResult actFetch = await TryPostJsonAsync(activationBase + "/v1/license/activate", reqBody).ConfigureAwait(false);
            if (actFetch.ReachedServer)
            {
                if (actFetch.StatusCode == HttpStatusCode.Forbidden)
                {
                    TryDeleteFile(GetBindingCachePath(profile));
                    TryDeleteFile(GetLicenseCachePath(profile));
                    string failCode = "already_used";
                    Dictionary<string, object> errObj = DeserializeStrict(actFetch.Body, 4096);
                    if (errObj != null && string.Equals(ReadString(errObj, "status"), "already_used_account", StringComparison.OrdinalIgnoreCase))
                    {
                        failCode = "already_used_account";
                    }
                    return MakeFail(failCode, keyHash, manifestRes.LicenseId, manifestRes.Plan, manifestRes.ExpiresAt, manifestRes.ExpiresAtUtc);
                }

                if (actFetch.StatusCode == HttpStatusCode.NotFound)
                {
                    TryDeleteFile(GetBindingCachePath(profile));
                    TryDeleteFile(GetLicenseCachePath(profile));
                    return MakeFail("not_found", keyHash);
                }

                if (actFetch.StatusCode == HttpStatusCode.OK && !string.IsNullOrEmpty(actFetch.Body))
                {
                    BindingReceiptCheckResult bRes = ValidateBindingReceiptJson(actFetch.Body, keyHash, currentHwidHash, EmbeddedBindPublicKeyXml, null, currentProfileHash);
                    if (bRes.IsValid)
                    {
                        try { WriteFileAtomic(GetBindingCachePath(profile), actFetch.Body); } catch { }
                        manifestRes.IsActivationBound = true;
                        manifestRes.BoundAt = bRes.BoundAt;
                        return manifestRes;
                    }
                    TryDeleteFile(GetBindingCachePath(profile));
                    return MakeFail(bRes.StatusCode, keyHash, manifestRes.LicenseId, manifestRes.Plan, manifestRes.ExpiresAt, manifestRes.ExpiresAtUtc);
                }
            }

            // Offline para o Worker: aceita somente recibo local recente assinado e travado neste PC + Conta
            string bindCachePath = GetBindingCachePath(profile);
            if (File.Exists(bindCachePath))
            {
                try
                {
                    TimeSpan bAge = DateTime.UtcNow - File.GetLastWriteTimeUtc(bindCachePath);
                    if (bAge <= TimeSpan.FromHours(OfflineCacheMaxAgeHours))
                    {
                        string cachedBind = File.ReadAllText(bindCachePath, Encoding.UTF8);
                        BindingReceiptCheckResult bCacheRes = ValidateBindingReceiptJson(cachedBind, keyHash, currentHwidHash, EmbeddedBindPublicKeyXml, null, currentProfileHash);
                        if (bCacheRes.IsValid)
                        {
                            manifestRes.IsActivationBound = true;
                            manifestRes.BoundAt = bCacheRes.BoundAt;
                            manifestRes.FromCache = true;
                            return manifestRes;
                        }
                    }
                    TryDeleteFile(bindCachePath);
                }
                catch
                {
                    TryDeleteFile(bindCachePath);
                }
            }

            return MakeFail("activation_offline", keyHash, manifestRes.LicenseId, manifestRes.Plan, manifestRes.ExpiresAt, manifestRes.ExpiresAtUtc);
        }

        public static string FormatShortStatus(LicenseCheckResult res, string lang)
        {
            if (res == null || !res.IsValid)
            {
                return I18n.T(lang, "lic.btn.blocked");
            }
            if (string.Equals(res.Plan, "trial", StringComparison.OrdinalIgnoreCase))
            {
                return res.DaysRemaining <= 1
                    ? I18n.T(lang, "lic.btn.trial1")
                    : I18n.Format(lang, "lic.btn.trial", res.DaysRemaining);
            }
            string dateStr = res.ExpiresAtUtc > DateTime.MinValue
                ? res.ExpiresAtUtc.ToLocalTime().ToString("dd/MM/yyyy")
                : res.ExpiresAt;
            return I18n.Format(lang, "lic.btn.active", dateStr);
        }

        public static string DescribeFailure(LicenseCheckResult res, string lang)
        {
            string code = (res != null && !string.IsNullOrEmpty(res.StatusCode)) ? res.StatusCode : "missing";
            return I18n.T(lang, "lic.reason." + code);
        }

        private static bool IsRevoked(string licenseId, string keyHash, List<SoulforgeRevokedEntry> entries)
        {
            if (entries == null || entries.Count == 0) return false;
            for (int i = 0; i < entries.Count; i++)
            {
                SoulforgeRevokedEntry e = entries[i];
                if (e == null) continue;
                if (!string.IsNullOrEmpty(e.LicenseId) && string.Equals(e.LicenseId, licenseId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (string.IsNullOrEmpty(e.LicenseId) && string.Equals(e.LicenseKeyHash, keyHash, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static List<SoulforgeRevokedEntry> LoadCachedRevoked(string profile)
        {
            string path = GetRevokedCachePath(profile);
            try
            {
                if (!File.Exists(path)) return new List<SoulforgeRevokedEntry>();
                string raw = File.ReadAllText(path, Encoding.UTF8);
                SoulforgeRevokedListResult res = ValidateRevokedJson(raw, EmbeddedPublicKeyXml);
                if (res.IsValid && res.Entries != null) return res.Entries;
                TryDeleteFile(path);
            }
            catch
            {
                TryDeleteFile(path);
            }
            return new List<SoulforgeRevokedEntry>();
        }

        private static void SaveCachedRevoked(string profile, string rawJson)
        {
            SoulforgeRevokedListResult incoming = ValidateRevokedJson(rawJson, EmbeddedPublicKeyXml);
            if (!incoming.IsValid) return;
            try
            {
                string path = GetRevokedCachePath(profile);
                if (File.Exists(path))
                {
                    SoulforgeRevokedListResult existing = ValidateRevokedJson(File.ReadAllText(path, Encoding.UTF8), EmbeddedPublicKeyXml);
                    if (existing.IsValid && incoming.UpdatedAtUtc < existing.UpdatedAtUtc) return;
                }
                WriteFileAtomic(path, rawJson);
            }
            catch { }
        }

        private static void SaveLicenseCache(string profile, string rawJson)
        {
            try { WriteFileAtomic(GetLicenseCachePath(profile), rawJson); } catch { }
        }

        private static void WriteFileAtomic(string path, string content)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            File.Copy(tmp, path, true);
            TryDeleteFile(tmp);
        }

        private static void TryDeleteFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        private static async Task<HttpFetchResult> TryGetAsync(string url)
        {
            HttpFetchResult r = new HttpFetchResult();
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true, MustRevalidate = true };
                    req.Headers.Pragma.ParseAdd("no-cache");
                    using (HttpResponseMessage resp = await Http.SendAsync(req).ConfigureAwait(false))
                    {
                        r.ReachedServer = true;
                        r.StatusCode = resp.StatusCode;
                        if (resp.IsSuccessStatusCode)
                        {
                            r.Body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        }
                    }
                }
            }
            catch
            {
                r.ReachedServer = false;
            }
            return r;
        }

        private static async Task<HttpFetchResult> TryPostJsonAsync(string url, string jsonBody)
        {
            HttpFetchResult r = new HttpFetchResult();
            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url))
                {
                    req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true, MustRevalidate = true };
                    req.Headers.Pragma.ParseAdd("no-cache");
                    req.Content = new StringContent(jsonBody ?? "{}", Encoding.UTF8, "application/json");
                    using (HttpResponseMessage resp = await Http.SendAsync(req).ConfigureAwait(false))
                    {
                        r.ReachedServer = true;
                        r.StatusCode = resp.StatusCode;
                        r.Body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
            }
            catch
            {
                r.ReachedServer = false;
            }
            return r;
        }

        private static bool VerifyRsaSha256(string payload, string sigBase64, string publicKeyXml)
        {
            if (string.IsNullOrEmpty(payload) || string.IsNullOrEmpty(sigBase64) || string.IsNullOrEmpty(publicKeyXml))
            {
                return false;
            }
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(payload);
                byte[] sig = Convert.FromBase64String(sigBase64);
                using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
                {
                    rsa.FromXmlString(publicKeyXml);
                    return rsa.VerifyData(data, CryptoConfig.MapNameToOID("SHA256"), sig);
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool TryParseUtc(string iso, out DateTime utc)
        {
            return DateTime.TryParse(
                iso,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out utc);
        }

        private static Dictionary<string, object> DeserializeStrict(string rawJson, int maxLen)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = maxLen;
                return ser.Deserialize<Dictionary<string, object>>(rawJson);
            }
            catch
            {
                return null;
            }
        }

        private static string ReadString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val).Trim();
            }
            return string.Empty;
        }

        private static int CompareRevokedEntries(SoulforgeRevokedEntry a, SoulforgeRevokedEntry b)
        {
            int c = string.Compare(a.LicenseKeyHash, b.LicenseKeyHash, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            c = string.Compare(a.LicenseId, b.LicenseId, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            c = string.Compare(a.RevokedAt, b.RevokedAt, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            return string.Compare(a.Reason, b.Reason, StringComparison.OrdinalIgnoreCase);
        }

        private static SoulforgeRevokedListResult MakeRevoked(bool valid, string code, string updatedAt, DateTime updatedUtc, List<SoulforgeRevokedEntry> entries)
        {
            SoulforgeRevokedListResult r = new SoulforgeRevokedListResult();
            r.IsValid = valid;
            r.StatusCode = code;
            r.UpdatedAt = updatedAt;
            r.UpdatedAtUtc = updatedUtc;
            r.Entries = entries ?? new List<SoulforgeRevokedEntry>();
            return r;
        }

        private static BindingReceiptCheckResult MakeBindFail(string code)
        {
            BindingReceiptCheckResult r = new BindingReceiptCheckResult();
            r.IsValid = false;
            r.StatusCode = code ?? "activation_invalid";
            r.BoundAt = string.Empty;
            r.ReceiptExpiresAtUtc = DateTime.MinValue;
            return r;
        }

        private static LicenseCheckResult MakeFail(string code, string keyHash, string licId = "", string plan = "", string exp = "", DateTime? expUtc = null)
        {
            LicenseCheckResult r = new LicenseCheckResult();
            r.IsValid = false;
            r.StatusCode = code;
            r.LicenseKeyHash = keyHash ?? string.Empty;
            r.LicenseId = licId ?? string.Empty;
            r.Plan = plan ?? string.Empty;
            r.ExpiresAt = exp ?? string.Empty;
            r.ExpiresAtUtc = expUtc ?? DateTime.MinValue;
            return r;
        }
    }
}
