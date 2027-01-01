using System;
using System.Collections.Generic;
using System.IO;

namespace DcmPlay
{
    // The folder with songList and song in it, laid out the way DCM has it
    static class SongFolder
    {
        // Where a song's files are, or null
        public static string Of(string root, Track track)
        {
            if (track.Folder == "")
                return null;
            string dir = Path.Combine(Path.Combine(root, "song"), track.Folder);
            return Directory.Exists(dir) ? Path.GetFullPath(dir) : null;
        }

        public static string Cover(string dir)
        {
            if (dir != null)
            foreach (string name in new[] { "cover", "folder", "thumbnail" })
            foreach (string end in new[] { ".jpg", ".png", ".jpeg" })
            if (File.Exists(Path.Combine(dir, name + end)))
                return Path.Combine(dir, name + end);
            return null;
        }

        // The first maid here is taken for the first dancer. With DCM only its start tells who takes which part;
        // a wrong guess costs nothing but time: the dance is then made at the start.
        public static void Prepare(string dir, Track track, List<Maid> here)
        {
            var wants = new List<Songs.Want>();
            for (int i = 0; dir != null && here != null && i < track.Dances.Count && i < here.Count; i++)
            {
                string f = track.Dances[i];
                if (Songs.IsVmd(f) && File.Exists(Path.Combine(dir, f)) && here[i] != null && here[i].body0 != null)
                    wants.Add(new Songs.Want { File = Path.Combine(dir, f), Maid = here[i] });
            }
            Songs.Wish(wants);
        }
    }
}
