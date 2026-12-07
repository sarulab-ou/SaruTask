using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace SaruTask
{
    public static class WorkingFolderService
    {
        private static readonly Regex CaseId = new Regex(@"^(?<id>[0-9]{4}-[0-9]{3})(?:_| +|$)", RegexOptions.CultureInvariant);
        private static readonly Regex DeviceName = new Regex(@"^(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static string DefaultRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "!!!重要なフォルダ", "!2026業務", "01_active"); }
        }

        public static string EnsureFolder(SearchEntry entry, string root)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.FullPath)) throw new ArgumentException("対象の項目がありません。");
            if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("作業フォルダーの保存先がありません。");
            string basePath = NormalizePath(root);
            string source = NormalizePath(entry.FullPath);
            string target;
            if (IsWithin(source, basePath))
            {
                target = entry.IsDirectory ? source : Path.GetDirectoryName(source);
                return EnsureSafeDirectory(basePath, target);
            }

            string relative = entry.IsDirectory ? null : IchoLink.FolderFromMarkdown(source, CancellationToken.None);
            if (relative == null) relative = entry.IsDirectory ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source);
            string[] segments = relative.Replace('\\', '/').Split('/');
            ValidateSegments(segments);
            target = Combine(basePath, segments);
            CheckExistingPath(basePath, basePath);
            CheckExistingPath(basePath, target);
            if (Directory.Exists(target)) return target;

            // Reuse a renamed case folder instead of creating a second folder for the same case.
            string firstPath = Path.Combine(basePath, segments[0]);
            if (!Directory.Exists(firstPath) && Directory.Exists(basePath))
            {
                var id = CaseId.Match(segments[0]);
                if (id.Success)
                {
                    var matches = new List<string>();
                    foreach (string candidate in Directory.EnumerateDirectories(basePath))
                    {
                        var candidateId = CaseId.Match(Path.GetFileName(candidate));
                        if (candidateId.Success && candidateId.Groups["id"].Value == id.Groups["id"].Value) matches.Add(candidate);
                    }
                    if (matches.Count > 1) throw new IOException("同じ案件IDの作業フォルダーが複数あります。materials_folderに正しいフォルダー名を指定してください。");
                    if (matches.Count == 1)
                    {
                        segments[0] = Path.GetFileName(matches[0]);
                        target = Combine(basePath, segments);
                    }
                }
            }
            return EnsureSafeDirectory(basePath, target);
        }

        private static string NormalizePath(string path)
        {
            string full = Path.GetFullPath(path);
            string volume = Path.GetPathRoot(full);
            return full.Length == volume.Length ? full : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool IsWithin(string path, string root)
        {
            return string.Equals(path, root, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static string Combine(string root, string[] segments)
        {
            string result = root;
            foreach (string segment in segments) result = Path.Combine(result, segment);
            result = NormalizePath(result);
            if (!IsWithin(result, root) || string.Equals(result, root, StringComparison.OrdinalIgnoreCase)) throw new IOException("作業フォルダーは指定された保存先の配下に作成してください。");
            return result;
        }

        private static void ValidateSegments(string[] segments)
        {
            foreach (string segment in segments)
            {
                if (string.IsNullOrWhiteSpace(segment) || segment == "." || segment == ".." || segment != segment.Trim() ||
                    segment.EndsWith(".", StringComparison.Ordinal) || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || DeviceName.IsMatch(segment))
                    throw new IOException("作業フォルダー名に使用できない名前・文字が含まれています。");
            }
        }

        private static string EnsureSafeDirectory(string root, string target)
        {
            CheckExistingPath(root, target);
            Directory.CreateDirectory(target);
            CheckExistingPath(root, target);
            return target;
        }

        private static void CheckExistingPath(string root, string target)
        {
            if (target == null || !IsWithin(target, root)) throw new IOException("作業フォルダーが指定された保存先の外にあります。");
            string current = target;
            while (true)
            {
                FileAttributes attributes;
                bool exists = true;
                try { attributes = File.GetAttributes(current); }
                catch (FileNotFoundException) { attributes = 0; exists = false; }
                catch (DirectoryNotFoundException) { attributes = 0; exists = false; }
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("リンクやジャンクション経由の作業フォルダーは開けません。実際の保存先を確認してください。");
                if (exists && (attributes & FileAttributes.Directory) == 0) throw new IOException("作業フォルダーと同じ名前のファイルが既にあります。");
                if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase)) break;
                current = Path.GetDirectoryName(current);
                if (current == null || !IsWithin(current, root)) throw new IOException("作業フォルダーの保存先を確認してください。");
            }
        }
    }
}
