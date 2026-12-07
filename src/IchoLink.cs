using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SaruTask
{
    public static class IchoLink
    {
        private const string BasePath = "/personal/u067239a_icho2_osaka-u_ac_jp/Documents/!学内業務/";
        private const string ViewId = "3826c9b0-7af4-49f7-b110-779ec85ff3f8";
        private static readonly Regex Field = new Regex(@"^([a-z_]+):\s*(.*)$", RegexOptions.CultureInvariant);
        private static readonly Regex CaseFolder = new Regex(@"^(?<year>[0-9]{4})-[0-9]{3}(?:_| +)\S", RegexOptions.CultureInvariant);

        // Only the small metadata header is read; body text is neither searched nor interpreted.
        public static string FromMarkdown(string path, CancellationToken cancellation)
        {
            string folder;
            if (!TryReadFolder(path, cancellation, out folder) || folder == null) return null;
            string target = BasePath + CaseFolder.Match(folder).Groups["year"].Value + "年度/" + folder;
            return "https://icho2-my.sharepoint.com/my?id=" + Uri.EscapeDataString(target) + "&viewid=" + ViewId;
        }

        public static string FolderFromMarkdown(string path, CancellationToken cancellation)
        {
            string folder;
            if (!TryReadFolder(path, cancellation, out folder))
                throw new InvalidDataException("Markdownの資料フォルダー情報が不正または曖昧です。materials_folder / onedrive_folderを確認してください。");
            return folder;
        }

        private static bool TryReadFolder(string path, CancellationToken cancellation, out string folder)
        {
            folder = null;
            cancellation.ThrowIfCancellationRequested();
            string materials = null, oneDrive = null;
            bool seenMaterials = false, seenOneDrive = false, started = false, frontMatter = false, ended = false;
            int remaining = 32768;
            using (var reader = new StreamReader(path, Encoding.UTF8, true))
            {
                for (int count = 0; count < 200; count++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    string line = ReadHeaderLine(reader, ref remaining);
                    if (line == null) { ended = remaining > 0 && !frontMatter; break; }
                    string trimmed = line.Trim();
                    if (!started)
                    {
                        if (trimmed.Length == 0) continue;
                        started = true;
                        if (trimmed == "---") { frontMatter = true; continue; }
                        if (trimmed.StartsWith("# ", StringComparison.Ordinal)) continue;
                    }
                    if (trimmed == "---" || (frontMatter && trimmed == "...")) { ended = true; break; }
                    if (trimmed.Length == 0) continue;
                    var field = Field.Match(line);
                    if (!field.Success)
                    {
                        if (!frontMatter) { ended = true; break; }
                        continue;
                    }
                    string name = field.Groups[1].Value;
                    if (name == "materials_folder")
                    {
                        if (seenMaterials) return false;
                        seenMaterials = true; materials = field.Groups[2].Value;
                    }
                    else if (name == "onedrive_folder")
                    {
                        if (seenOneDrive) return false;
                        seenOneDrive = true; oneDrive = field.Groups[2].Value;
                    }
                }
            }
            cancellation.ThrowIfCancellationRequested();
            if (!ended) return false;
            if (!TryScalar(materials, out folder)) return false;
            if (string.IsNullOrEmpty(folder))
            {
                if (!TryScalar(oneDrive, out folder)) return false;
                if (string.IsNullOrEmpty(folder)) { folder = null; return true; }
                folder = folder.Replace('\\', '/').TrimEnd('/');
                // Legacy headers store the old OneDrive root before the case folder.
                var legacy = Regex.Match(folder, @"^OneDrive/[0-9]{4}_業務/01_案件/(?:active|closed|archive)/(.+)$", RegexOptions.CultureInvariant);
                if (!legacy.Success) return false;
                folder = legacy.Groups[1].Value;
            }
            folder = folder.Replace('\\', '/').TrimEnd('/');
            string[] segments = folder.Split('/');
            if (segments.Length == 0) return false;
            var match = CaseFolder.Match(segments[0]);
            if (!match.Success) return false;
            foreach (string segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == ".." || segment != segment.Trim() || segment.EndsWith(".", StringComparison.Ordinal)) return false;
                if (segment.IndexOfAny(new[] { ':', '*', '?', '"', '<', '>', '|' }) >= 0) return false;
                foreach (char ch in segment) if (char.IsControl(ch)) return false;
            }
            return true;
        }

        private static string ReadHeaderLine(StreamReader reader, ref int remaining)
        {
            var text = new StringBuilder();
            while (remaining > 0)
            {
                int value = reader.Read();
                if (value < 0) return text.Length == 0 ? null : text.ToString();
                remaining--;
                if (value == '\n') return text.ToString().TrimEnd('\r');
                text.Append((char)value);
            }
            return null;
        }

        private static bool TryScalar(string value, out string scalar)
        {
            scalar = null;
            if (value == null) return true;
            value = value.Trim();
            if (value.Length == 0 || value == "~" || value.Equals("null", StringComparison.OrdinalIgnoreCase)) return true;
            if (value[0] == '\'' || value[0] == '"' || value[0] == '`')
            {
                if (value.Length < 2 || value[value.Length - 1] != value[0]) return false;
                scalar = value.Substring(1, value.Length - 2);
                if (value[0] == '\'') scalar = scalar.Replace("''", "'");
            }
            else
            {
                int comment = value.IndexOf(" #", StringComparison.Ordinal);
                scalar = comment < 0 ? value : value.Substring(0, comment).TrimEnd();
            }
            return true;
        }
    }
}
