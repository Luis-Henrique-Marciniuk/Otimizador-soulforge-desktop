using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace SoulForgeDesktop
{
    public static class CrossAccountBus
    {
        private const string BusMutexName = "Local\\SoulForgeDesktop_RosterSyncBus";
        private const long MaxAgeMs = 24L * 60L * 60L * 1000L;

        public static string GetSharedDir()
        {
            return Path.Combine(ProfileManager.GetRootDir(), "shared");
        }

        public static string GetBusFilePath()
        {
            return Path.Combine(GetSharedDir(), "roster-sync.json");
        }

        public static string UpsertSnapshot(string profile, Dictionary<string, object> snapshot)
        {
            string safeProfile = Program.SanitizeProfileName(profile);
            return WithBusLock(delegate
            {
                long nowMs = GetUnixTimeMs();
                JavaScriptSerializer json = CreateSerializer();
                Dictionary<string, object> accounts = LoadAccountsUnlocked(json);

                Dictionary<string, object> clean = new Dictionary<string, object>(StringComparer.Ordinal);
                clean["profile"] = safeProfile;
                clean["playerName"] = ReadSafeString(snapshot, "playerName", 40);
                clean["updatedAt"] = nowMs;
                clean["bagUpgrades"] = ReadSafeList(snapshot, "bagUpgrades", 80);
                clean["wantedSlots"] = ReadSafeList(snapshot, "wantedSlots", 40);

                accounts[safeProfile] = clean;
                PruneOldAccounts(accounts, nowMs);

                Dictionary<string, object> payload = new Dictionary<string, object>(StringComparer.Ordinal);
                payload["updatedAt"] = nowMs;
                payload["accounts"] = accounts;

                string serialized = json.Serialize(payload);
                WriteBusFileUnlocked(serialized);
                return serialized;
            });
        }

        public static string ReadBusJson()
        {
            return WithBusLock(delegate
            {
                string path = GetBusFilePath();
                if (!File.Exists(path))
                {
                    return "{\"updatedAt\":0,\"accounts\":{}}";
                }
                string raw = File.ReadAllText(path, Encoding.UTF8);
                return string.IsNullOrEmpty(raw) ? "{\"updatedAt\":0,\"accounts\":{}}" : raw;
            });
        }

        public static bool RemoveProfileSnapshot(string profile)
        {
            string safeProfile = Program.SanitizeProfileName(profile);
            bool removed = false;
            WithBusLock(delegate
            {
                long nowMs = GetUnixTimeMs();
                JavaScriptSerializer json = CreateSerializer();
                Dictionary<string, object> accounts = LoadAccountsUnlocked(json);
                if (accounts.Remove(safeProfile))
                {
                    removed = true;
                    Dictionary<string, object> payload = new Dictionary<string, object>(StringComparer.Ordinal);
                    payload["updatedAt"] = nowMs;
                    payload["accounts"] = accounts;
                    WriteBusFileUnlocked(json.Serialize(payload));
                }
                return "{}";
            });
            return removed;
        }

        private static string WithBusLock(Func<string> action)
        {
            Mutex mutex = null;
            bool acquired = false;
            try
            {
                mutex = new Mutex(false, BusMutexName);
                try
                {
                    acquired = mutex.WaitOne(2000);
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }
                return action();
            }
            catch
            {
                return "{\"updatedAt\":0,\"accounts\":{}}";
            }
            finally
            {
                if (mutex != null)
                {
                    if (acquired)
                    {
                        try { mutex.ReleaseMutex(); } catch { }
                    }
                    try { mutex.Dispose(); } catch { }
                }
            }
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer json = new JavaScriptSerializer();
            json.MaxJsonLength = 2 * 1024 * 1024;
            return json;
        }

        private static Dictionary<string, object> LoadAccountsUnlocked(JavaScriptSerializer json)
        {
            Dictionary<string, object> accounts = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = GetBusFilePath();
                if (!File.Exists(path))
                {
                    return accounts;
                }
                string raw = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(raw))
                {
                    return accounts;
                }
                Dictionary<string, object> root = json.Deserialize<Dictionary<string, object>>(raw);
                if (root == null)
                {
                    return accounts;
                }
                object accObj;
                if (root.TryGetValue("accounts", out accObj) && accObj is Dictionary<string, object>)
                {
                    Dictionary<string, object> existing = (Dictionary<string, object>)accObj;
                    foreach (KeyValuePair<string, object> kv in existing)
                    {
                        if (!string.IsNullOrEmpty(kv.Key) && kv.Value is Dictionary<string, object>)
                        {
                            accounts[kv.Key] = kv.Value;
                        }
                    }
                }
            }
            catch
            {
                // Recomeça com dicionário vazio se o JSON estiver corrompido
            }
            return accounts;
        }

        private static void PruneOldAccounts(Dictionary<string, object> accounts, long nowMs)
        {
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, object> kv in accounts)
            {
                Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                if (entry == null)
                {
                    stale.Add(kv.Key);
                    continue;
                }
                long updatedAt = ReadLong(entry, "updatedAt");
                if (updatedAt <= 0 || nowMs - updatedAt > MaxAgeMs)
                {
                    stale.Add(kv.Key);
                }
            }
            for (int i = 0; i < stale.Count; i++)
            {
                accounts.Remove(stale[i]);
            }
        }

        private static void WriteBusFileUnlocked(string serialized)
        {
            string dir = GetSharedDir();
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string path = GetBusFilePath();
            string tmpPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmpPath, serialized, new UTF8Encoding(false));
                File.Copy(tmpPath, path, true);
            }
            finally
            {
                try
                {
                    if (File.Exists(tmpPath))
                    {
                        File.Delete(tmpPath);
                    }
                }
                catch
                {
                }
            }
        }

        private static string ReadSafeString(Dictionary<string, object> dict, string key, int maxLen)
        {
            if (dict == null)
            {
                return string.Empty;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return string.Empty;
            }
            string s = Convert.ToString(val).Trim();
            if (s.Length > maxLen)
            {
                s = s.Substring(0, maxLen);
            }
            return s;
        }

        private static long ReadLong(Dictionary<string, object> dict, string key)
        {
            if (dict == null)
            {
                return 0;
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return 0;
            }
            long n;
            return long.TryParse(Convert.ToString(val), out n) ? n : 0;
        }

        private static object[] ReadSafeList(Dictionary<string, object> dict, string key, int maxItems)
        {
            if (dict == null)
            {
                return new object[0];
            }
            object val;
            if (!dict.TryGetValue(key, out val) || val == null)
            {
                return new object[0];
            }

            System.Collections.IEnumerable seq = val as System.Collections.IEnumerable;
            if (seq == null || val is string)
            {
                return new object[0];
            }

            List<object> items = new List<object>();
            foreach (object item in seq)
            {
                if (items.Count >= maxItems)
                {
                    break;
                }
                if (item is Dictionary<string, object>)
                {
                    items.Add(item);
                }
            }
            return items.ToArray();
        }

        private static long GetUnixTimeMs()
        {
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            return (long)(DateTime.UtcNow - epoch).TotalMilliseconds;
        }
    }
}
