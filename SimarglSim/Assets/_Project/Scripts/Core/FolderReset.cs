using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Simargl.World
{

    internal static class FolderReset
    {
        private static readonly string[] TrainingFolders = { "datasets", "prepared_datasets" };
        private static readonly string[] MediaFolders = { "Photos", "Videos" };

        private static void CheckPath(string path)
        {
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            {
                if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Недоступна папка або посилання: " + dir.FullName);
            }
        }

        public static string MoveAside(string root)
        {
            return Archive(root, TrainingFolders, Path.Combine(root,"storage"));
        }

        public static DirectoryInfo PrepareMedia(string root)
        {
            var folder = new DirectoryInfo(root);
            if (folder.Parent == null || folder.Name != "GeneratedDatasets")
                throw new IOException("Unexpected media folder.");
            CheckPath(folder.Parent.FullName);
            Directory.CreateDirectory(folder.FullName);
            CheckPath(folder.FullName);
            foreach (var name in MediaFolders)
            {
                var path = Path.Combine(folder.FullName, name);
                Directory.CreateDirectory(path);
                CheckPath(path);
            }
            return folder;
        }

        public static void ClearMedia(string root, string expected)
        {
            if (!Path.GetFullPath(root).Equals(Path.GetFullPath(expected),StringComparison.OrdinalIgnoreCase))
                throw new IOException("Шлях до сховища змінився.");
            var folder = PrepareMedia(expected);
            var entries = new List<FileSystemInfo>();
            foreach (string name in MediaFolders)
            {
                var dir = new DirectoryInfo(Path.Combine(folder.FullName,name));
                Collect(dir,dir.FullName+Path.DirectorySeparatorChar,entries);
            }
            foreach (var entry in entries)
            {
                CheckPath(Path.GetDirectoryName(entry.FullName));
                entry.Refresh();
                if (!entry.Exists) continue;
                if ((entry.Attributes & FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Виявлено посилання. "+entry.FullName);
                if ((entry.Attributes & FileAttributes.ReadOnly)!=0)
                    entry.Attributes &= ~FileAttributes.ReadOnly;
                if (entry is DirectoryInfo dir) dir.Delete(false);
                else entry.Delete();
            }
            foreach (string name in MediaFolders)
            {
                var path = Path.Combine(folder.FullName,name);
                Directory.CreateDirectory(path);
                CheckPath(path);
                if (Directory.EnumerateFileSystemEntries(path).Any())
                    throw new IOException("У папці залишилися файли. "+path);
            }
        }

        private static void Collect(DirectoryInfo dir,string prefix,List<FileSystemInfo> entries)
        {
            foreach (var child in dir.EnumerateFileSystemInfos())
            {
                if (!child.FullName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
                    (child.Attributes & FileAttributes.ReparsePoint)!=0)
                    throw new IOException("Небезпечний шлях або посилання. "+child.FullName);
                if (child is DirectoryInfo nested) Collect(nested,prefix,entries);
                entries.Add(child);
            }
        }

        private static string Archive(string root, string[] names, string storage)
        {
            root = Path.GetFullPath(root);
            CheckPath(root);
            foreach (var name in names) CheckPath(Path.Combine(root, name));
            if (!names.Any(n => Directory.EnumerateFileSystemEntries(Path.Combine(root, n)).Any()))
                return "Обидві папки вже порожні.";
            Directory.CreateDirectory(storage);
            CheckPath(storage);
            var backup = Path.Combine(storage, "previous-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") +
                "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(backup);
            CheckPath(backup);
            var moved = new Stack<string>();
            try
            {
                foreach (var name in names)
                {
                    var path = Path.Combine(root, name);
                    Directory.Move(path, Path.Combine(backup, name));
                    moved.Push(name);
                }
                foreach (var name in names) Directory.CreateDirectory(Path.Combine(root, name));
            }
            catch (Exception error)
            {
                var failures = new List<Exception> { error };
                foreach (var name in moved)
                {
                    string target = Path.Combine(root, name);
                    try
                    {

                        if (Directory.Exists(target)) Directory.Move(target, Path.Combine(backup, "new-" + name));
                        Directory.Move(Path.Combine(backup, name), target);
                    }
                    catch (Exception rollback) when (rollback is IOException || rollback is UnauthorizedAccessException) { failures.Add(rollback); }
                }
                throw new IOException("Операцію перервано. Перевірте обидві папки та " + backup, new AggregateException(failures));
            }
            return "Попередні файли збережено в " + backup;
        }
    }
}
