using System;
using System.IO;
using System.Text;

namespace Overwound.Core
{
    /// <summary>Crash-safe save files: write aside, flush, keep the previous file as a backup, then swap.</summary>
    public sealed class SaveStore
    {
        readonly string _main, _backup, _temp;
        readonly int _rings;
        bool _blocked;

        public SaveStore(string directory, int rings)
        {
            Directory.CreateDirectory(directory);
            _main = Path.Combine(directory, "overwound.json");
            _backup = _main + ".bak";
            _temp = _main + ".tmp";
            _rings = rings;
        }

        /// <summary>True when the save on disk came from a newer version of the game. It is then never overwritten.</summary>
        public bool ReadOnly => _blocked;

        public bool Write(SaveFile file)
        {
            if (_blocked) return false;
            file.Sequence++;
            byte[] bytes = Encoding.UTF8.GetBytes(SaveCodec.Encode(file));
            using (var fs = new FileStream(_temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(_main))
            {
                if (File.Exists(_backup)) File.Delete(_backup);
                File.Move(_main, _backup);
            }
            File.Move(_temp, _main);
            return true;
        }

        public SaveFile Load()
        {
            bool unread = false;
            foreach (string path in new[] { _main, _backup })
            {
                if (!File.Exists(path)) continue;
                string json;
                try { json = File.ReadAllText(path); } catch (Exception) { unread = true; continue; }
                LoadStatus status = SaveCodec.Decode(json, _rings, out SaveFile file);
                if (status == LoadStatus.Newer) { _blocked = true; return null; }
                if (file != null) return file;
                try { File.Copy(path, path + ".corrupt", true); } catch (Exception) { }
            }
            if (unread) _blocked = true; // a save exists but could not be opened: never replace it with a new game
            return null;
        }
    }
}
