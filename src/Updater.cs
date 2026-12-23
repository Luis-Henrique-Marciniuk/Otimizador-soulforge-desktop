using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SoulForgeDesktop
{
    public sealed class UpdateResult
    {
        public bool Success { get; set; }
        public bool Updated { get; set; }
        public bool UpdateAvailable { get; set; }
        public string Message { get; set; }
        public string RemoteVersion { get; set; }
        public string RemoteOptimizerVersion { get; set; }
        public string LocalSha256 { get; set; }
        public string RemoteSha256 { get; set; }
    }

    public static class Updater
    {
        public const string AppVersion = "1.1.1";
        private const string ScriptFileName = "optimizer.user.js";
        private const string UpdateSourceFileName = "update-source.txt";

        private static readonly Regex RepoSlugRegex =
            new Regex("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", RegexOptions.Compiled);

        private static readonly Regex Sha256Regex =
            new Regex("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("OtimizadorSoulForgeDesktop/" + AppVersion);
            return client;
        }

        public static Task<UpdateResult> CheckAvailableAsync()
        {
            return CheckAvailableAsync(AppDomain.CurrentDomain.BaseDirectory);
        }

        private sealed class ManifestFetchResult
        {
            public UpdateResult Error;
            public string Repo;
            public string RemoteVersion;
            public string RemoteOptimizerVersion;
            public string ScriptUrl;
            public string RemoteSha256;
            public string LocalPath;
            public string LocalSha256;
        }

        private static async Task<ManifestFetchResult> FetchAndValidateManifestAsync(string appDir)
        {
            ManifestFetchResult res = new ManifestFetchResult();

            if (string.IsNullOrEmpty(appDir) || !Directory.Exists(appDir))
            {
                res.Error = Fail("Diretório do aplicativo inválido.");
                return res;
            }

            string sourcePath = Path.Combine(appDir, UpdateSourceFileName);
            if (!File.Exists(sourcePath))
            {
                res.Error = Fail("Arquivo update-source.txt não encontrado em: " + sourcePath);
                return res;
            }

            string repo;
            try
            {
                repo = File.ReadAllText(sourcePath, Encoding.UTF8).Trim();
            }
            catch (Exception ex)
            {
                res.Error = Fail("Não foi possível ler update-source.txt: " + ex.Message);
                return res;
            }

            if (!RepoSlugRegex.IsMatch(repo))
            {
                res.Error = Fail("Formato inválido em update-source.txt. Esperado: owner/repo.");
                return res;
            }

            string manifestUrl = string.Format(
                "https://github.com/{0}/releases/latest/download/manifest.json",
                repo);

            string manifestJson;
            try
            {
                manifestJson = await Http.GetStringAsync(manifestUrl).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                res.Error = Fail("Falha ao baixar manifest.json:\r\n" + manifestUrl + "\r\n\r\n" + ex.Message);
                return res;
            }

            string remoteVersion;
            string remoteOptVersion;
            string scriptUrl;
            string remoteSha;
            string parseError;

            if (!TryParseManifest(manifestJson, repo, out remoteVersion, out remoteOptVersion, out scriptUrl, out remoteSha, out parseError))
            {
                res.Error = Fail("manifest.json inválido: " + parseError);
                return res;
            }

            string localPath = Path.Combine(appDir, ScriptFileName);
            string localSha = File.Exists(localPath) ? ComputeSha256(localPath) : string.Empty;

            res.Repo = repo;
            res.RemoteVersion = remoteVersion;
            res.RemoteOptimizerVersion = remoteOptVersion;
            res.ScriptUrl = scriptUrl;
            res.RemoteSha256 = remoteSha;
            res.LocalPath = localPath;
            res.LocalSha256 = localSha;
            return res;
        }

        public static async Task<UpdateResult> CheckAvailableAsync(string appDir)
        {
            ManifestFetchResult fetch = await FetchAndValidateManifestAsync(appDir).ConfigureAwait(false);
            if (fetch.Error != null)
            {
                return fetch.Error;
            }

            bool available = string.IsNullOrEmpty(fetch.LocalSha256) ||
                             !string.Equals(fetch.LocalSha256, fetch.RemoteSha256, StringComparison.OrdinalIgnoreCase);

            return new UpdateResult
            {
                Success = true,
                Updated = false,
                UpdateAvailable = available,
                RemoteVersion = fetch.RemoteVersion,
                RemoteOptimizerVersion = fetch.RemoteOptimizerVersion,
                LocalSha256 = fetch.LocalSha256,
                RemoteSha256 = fetch.RemoteSha256,
                Message = available
                    ? string.Format(
                        "Atualização disponível!\r\n\r\nRelease: {0}\r\nOptimizer: {1}\r\nNovo SHA-256: {2}",
                        string.IsNullOrEmpty(fetch.RemoteVersion) ? "(não informada)" : fetch.RemoteVersion,
                        string.IsNullOrEmpty(fetch.RemoteOptimizerVersion) ? "(não informada)" : fetch.RemoteOptimizerVersion,
                        fetch.RemoteSha256)
                    : string.Format(
                        "Você já está na versão mais recente.\r\n\r\nRelease: {0}\r\nOptimizer: {1}\r\nSHA-256: {2}",
                        string.IsNullOrEmpty(fetch.RemoteVersion) ? "(não informada)" : fetch.RemoteVersion,
                        string.IsNullOrEmpty(fetch.RemoteOptimizerVersion) ? "(não informada)" : fetch.RemoteOptimizerVersion,
                        fetch.LocalSha256)
            };
        }

        public static Task<UpdateResult> CheckAndUpdateAsync()
        {
            return CheckAndUpdateAsync(AppDomain.CurrentDomain.BaseDirectory);
        }

        public static async Task<UpdateResult> CheckAndUpdateAsync(string appDir)
        {
            ManifestFetchResult fetch = await FetchAndValidateManifestAsync(appDir).ConfigureAwait(false);
            if (fetch.Error != null)
            {
                return fetch.Error;
            }

            string remoteVersion = fetch.RemoteVersion;
            string remoteOptVersion = fetch.RemoteOptimizerVersion;
            string scriptUrl = fetch.ScriptUrl;
            string remoteSha = fetch.RemoteSha256;
            string localPath = fetch.LocalPath;
            string localSha = fetch.LocalSha256;

            if (!string.IsNullOrEmpty(localSha) &&
                string.Equals(localSha, remoteSha, StringComparison.OrdinalIgnoreCase))
            {
                return new UpdateResult
                {
                    Success = true,
                    Updated = false,
                    UpdateAvailable = false,
                    RemoteVersion = remoteVersion,
                    RemoteOptimizerVersion = remoteOptVersion,
                    LocalSha256 = localSha,
                    RemoteSha256 = remoteSha,
                    Message = string.Format(
                        "Você já está na versão mais recente.\r\n\r\nRelease: {0}\r\nOptimizer: {1}\r\nSHA-256: {2}",
                        string.IsNullOrEmpty(remoteVersion) ? "(não informada)" : remoteVersion,
                        string.IsNullOrEmpty(remoteOptVersion) ? "(não informada)" : remoteOptVersion,
                        localSha)
                };
            }

            string tempPath = localPath + ".tmp";
            string backupPath = localPath + ".bak";

            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }

                byte[] payload = await Http.GetByteArrayAsync(scriptUrl).ConfigureAwait(false);
                File.WriteAllBytes(tempPath, payload);

                string downloadedSha = ComputeSha256(tempPath);
                if (!string.Equals(downloadedSha, remoteSha, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(tempPath);
                    return new UpdateResult
                    {
                        Success = false,
                        Updated = false,
                        RemoteVersion = remoteVersion,
                        RemoteOptimizerVersion = remoteOptVersion,
                        LocalSha256 = localSha,
                        RemoteSha256 = remoteSha,
                        Message = string.Format(
                            "Atualização abortada: SHA-256 do arquivo baixado não confere.\r\n\r\nEsperado: {0}\r\nRecebido: {1}",
                            remoteSha,
                            downloadedSha)
                    };
                }

                bool hadLocalFile = File.Exists(localPath);
                if (hadLocalFile)
                {
                    if (File.Exists(backupPath))
                    {
                        File.Delete(backupPath);
                    }
                    File.Move(localPath, backupPath);
                }

                try
                {
                    File.Move(tempPath, localPath);
                }
                catch (Exception moveEx)
                {
                    if (hadLocalFile && File.Exists(backupPath) && !File.Exists(localPath))
                    {
                        try
                        {
                            File.Move(backupPath, localPath);
                        }
                        catch
                        {
                            // Mantém o .bak preservado para recuperação manual
                        }
                    }

                    TryDeleteFile(tempPath);
                    return new UpdateResult
                    {
                        Success = false,
                        Updated = false,
                        RemoteVersion = remoteVersion,
                        RemoteOptimizerVersion = remoteOptVersion,
                        LocalSha256 = localSha,
                        RemoteSha256 = remoteSha,
                        Message = "Falha ao substituir optimizer.user.js local (backup .bak preservado se aplicável): " + moveEx.Message
                    };
                }

                if (File.Exists(backupPath))
                {
                    TryDeleteFile(backupPath);
                }

                return new UpdateResult
                {
                    Success = true,
                    Updated = true,
                    RemoteVersion = remoteVersion,
                    RemoteOptimizerVersion = remoteOptVersion,
                    LocalSha256 = downloadedSha,
                    RemoteSha256 = remoteSha,
                    Message = string.Format(
                        "optimizer.user.js atualizado com sucesso!\r\n\r\nRelease: {0}\r\nOptimizer: {1}\r\nSHA-256 validado: {2}",
                        string.IsNullOrEmpty(remoteVersion) ? "(não informada)" : remoteVersion,
                        string.IsNullOrEmpty(remoteOptVersion) ? "(não informada)" : remoteOptVersion,
                        downloadedSha)
                };
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempPath);
                return new UpdateResult
                {
                    Success = false,
                    Updated = false,
                    RemoteVersion = remoteVersion,
                    RemoteOptimizerVersion = remoteOptVersion,
                    LocalSha256 = localSha,
                    RemoteSha256 = remoteSha,
                    Message = "Erro ao baixar ou aplicar atualização:\r\n" + ex.Message
                };
            }
        }

        public static string ComputeSha256(string filePath)
        {
            using (FileStream stream = File.OpenRead(filePath))
            using (SHA256 sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(stream);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static bool TryParseManifest(
            string json,
            string repo,
            out string version,
            out string optimizerVersion,
            out string scriptUrl,
            out string sha256,
            out string error)
        {
            version = string.Empty;
            optimizerVersion = string.Empty;
            scriptUrl = string.Empty;
            sha256 = string.Empty;
            error = string.Empty;

            Dictionary<string, object> root;
            try
            {
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                root = serializer.Deserialize<Dictionary<string, object>>(json);
            }
            catch (Exception ex)
            {
                error = "Erro ao interpretar JSON: " + ex.Message;
                return false;
            }

            if (root == null)
            {
                error = "JSON vazio.";
                return false;
            }

            version = ReadString(root, "version");
            optimizerVersion = ReadString(root, "optimizerVersion");

            object filesObj;
            if (!root.TryGetValue("files", out filesObj))
            {
                error = "Campo 'files' ausente.";
                return false;
            }

            Dictionary<string, object> files = filesObj as Dictionary<string, object>;
            if (files == null)
            {
                error = "Campo 'files' não é um objeto.";
                return false;
            }

            object optObj;
            if (!files.TryGetValue(ScriptFileName, out optObj))
            {
                error = "Entrada 'files[\"optimizer.user.js\"]' ausente.";
                return false;
            }

            Dictionary<string, object> optEntry = optObj as Dictionary<string, object>;
            if (optEntry == null)
            {
                error = "Entrada 'files[\"optimizer.user.js\"]' inválida.";
                return false;
            }

            scriptUrl = ReadString(optEntry, "url");
            sha256 = ReadString(optEntry, "sha256").ToLowerInvariant();

            if (!Sha256Regex.IsMatch(sha256))
            {
                error = "SHA-256 ausente ou inválido.";
                return false;
            }

            string allowedPrefix = string.Format("https://github.com/{0}/releases/download/", repo);
            if (string.IsNullOrEmpty(scriptUrl) ||
                !scriptUrl.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase) ||
                !scriptUrl.EndsWith("/" + ScriptFileName, StringComparison.OrdinalIgnoreCase))
            {
                error = "URL do script fora do padrão permitido para " + repo + ".";
                return false;
            }

            return true;
        }

        private static string ReadString(Dictionary<string, object> dict, string key)
        {
            object value;
            if (dict.TryGetValue(key, out value) && value != null)
            {
                return Convert.ToString(value).Trim();
            }
            return string.Empty;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignora erro ao limpar arquivo temporário
            }
        }

        private static UpdateResult Fail(string message)
        {
            return new UpdateResult
            {
                Success = false,
                Updated = false,
                Message = message
            };
        }
    }
}
