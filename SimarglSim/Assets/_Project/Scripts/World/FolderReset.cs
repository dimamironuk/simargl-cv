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

        public static string ArchiveMedia(string root)
        {
            var folder = new DirectoryInfo(root);
            if (folder.Parent == null || folder.Name != "GeneratedDatasets")
                throw new IOException("Unexpected media folder.");
            Directory.CreateDirectory(folder.FullName);
            CheckPath(folder.FullName);
            foreach (var name in MediaFolders) Directory.CreateDirectory(Path.Combine(folder.FullName,name));
            return Archive(folder.FullName,MediaFolders,Path.Combine(folder.Parent.FullName,"GeneratedDatasetsArchive"));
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
                foreach (var name in moved)
                {
                    string target = Path.Combine(root, name);
                    try
                    {

                        if (Directory.Exists(target)) Directory.Move(target, Path.Combine(backup, "new-" + name));
                        Directory.Move(Path.Combine(backup, name), target);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                throw new IOException("Операцію перервано. Перевірте обидві папки та " + backup, error);
            }
            return "Попередні файли збережено в " + backup;
        }
    }
}
