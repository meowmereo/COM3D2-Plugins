using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;
using Shared;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DcmPlay
{
    public enum Style { Dark, Light }
    public enum Order { AsListed, Title, Artist }

    public sealed class Settings
    {
        public ConfigEntry<bool> Fit;       // the camera to the maid's height
        public ConfigEntry<bool> Next, Again, Shuffle;   // what comes after a song: another one, the same one
        public ConfigEntry<bool> Hides;     // out of the way while a dance is on
        public ConfigEntry<bool> Theirs;    // DCM's own lists among "All lists"
        public ConfigEntry<Style> Style;
        public ConfigEntry<Order> Order;
        public ConfigEntry<string> List;    // the one song list shown, empty = all
        public ConfigEntry<string> Place;   // of the window and the bar
        public string Favourites, Cameras;  // files
        public Stages Stages;               // the room for a song
    }

    // Tells when the mouse comes and goes, and leaves the wheel to the list
    sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<bool> On;
        public void OnPointerEnter(PointerEventData e) { On(true); }
        public void OnPointerExit(PointerEventData e) { On(false); }
        void OnDisable() { On(false); }
    }

    // The song window: a panel with the list, and a small bar for while the dance is on.
    // Buttons only note what to do; it is done in Update, where DCM does its own work.
    public sealed class Player
    {
        static readonly Color clear = new Color(1, 1, 1, 0);
        static Color back, raised, line, accent, bright, dim, tint;   // tint: laid on what the mouse is on
        static float shade;   // strength of the shadows

        static void Dress(Style style)
        {
            bool light = style == Style.Light;
            back = light ? Hex(0xFAF8FC, 0.97f) : Hex(0x16131C, 0.96f);
            raised = Hex(light ? 0xEEEAF3 : 0x221E2B);
            line = Hex(light ? 0xDCD5E5 : 0x2E2938);
            accent = Hex(light ? 0xE23F7E : 0xFF6B9F);
            bright = Hex(light ? 0x241F2C : 0xF5F2F8);
            dim = Hex(light ? 0x6E657D : 0x9D95AB);
            tint = light ? Color.black : Color.white;
            shade = light ? 0.5f : 1;
        }

        static Color Lit(float a) { return new Color(tint.r, tint.g, tint.b, a); }
        static ColorBlock Glow(float on, float down) { return new ColorBlock { normalColor = Lit(0), highlightedColor = Lit(on), pressedColor = Lit(down), disabledColor = Lit(0), colorMultiplier = 1, fadeDuration = 0.08f }; }

        const float RowHeight = 60, Gap = 20;

        readonly IDeck deck;
        readonly Tweaks tweaks;
        readonly Settings set;
        readonly Action<string> error;
        readonly System.Random random = new System.Random();
        readonly HashSet<string> favourites = new HashSet<string>();
        readonly Dictionary<string, Texture2D> covers = new Dictionary<string, Texture2D>();

        List<Track> all = new List<Track>(), listed = new List<Track>(), shown = new List<Track>(), mixed = new List<Track>();   // mixed: shown, in the order of shuffle
        readonly HashSet<string> cameras = new HashSet<string>();   // versions chosen last, when it is not the first
        Track about;             // the song whose camera and timing are open
        bool wished;             // asked is being prepared
        Track ahead, neighbour;  // made in advance, and the one that would be next
        float neighbourSince;
        Track chosen;            // the song in the lower part
        int cameraIndex;
        string current;          // what DCM plays, if it was started here
        bool visible, small, over, seeking, setting, loaded, onlyLiked;
        float messageUntil, seekTo = -1, shownTime = -1;
        Track asked;             // chosen, but not started yet: starting blocks the game for a second or two
        float askedAt, settled, goOn = -1;   // goOn: where the last version of the song was
        bool keepPlace, goOnPaused;
        Action todo;
        bool away, moving;       // away: out of sight while the song goes on, an eye brings it back
        float wanted;            // when the window was last needed
        float eyeUntil;
        Vector3 mouse;

        GameObject root, eye;
        CanvasGroup eyeFade;
        RectTransform eyeAt, panelEye, barEye;
        CanvasGroup fade;
        RectTransform panel, bar, content;
        ScrollRect scroll;
        InputField search;
        Text count, empty, listName;
        GameObject menu, tuning;
        Text tuned, distance, height, time, cameraTime;
        Image tuneIcon, sortIcon;
        RectTransform hint;
        Text hintText;
        readonly List<Row> rows = new List<Row>();
        readonly List<Image> chips = new List<Image>();
        readonly List<Text> chipTexts = new List<Text>();
        readonly List<Deck> decks = new List<Deck>();   // the lower part of the panel, and the bar
        Font font, bold;

        sealed class Art { public Image Box; public Text Letter; public RawImage Picture; public Mask Mask; }
        sealed class Row { public RectTransform Rect; public Image Back, Heart, More; public Art Art; public Text Title, Info; public Track Track; }
        sealed class Deck { public Art Art; public Text Title, Info, Now, End, Camera; public GameObject CameraButton; public Slider Slider; public Image Play, Next, Shuffle, View; public float Width; }

        public Player(IDeck deck, Tweaks tweaks, Settings settings, Action<string> error)
        {
            this.deck = deck;
            this.tweaks = tweaks;
            set = settings;
            this.error = error;
        }

        // The game must not react to the mouse while it is on the window
        public bool Over { get { return over; } }

        public void Toggle()
        {
            if (visible && away)
            { Back(); return; }
            visible = !visible;
            Back();
            if (!visible)
                return;
            if (root == null)
            { Build(); Return(); }
            root.SetActive(true);
            if (!loaded)
                todo = () => Load(false);
        }

        // Out of sight, and back. The song goes on.
        void Away() { CloseLists(); away = true; eyeUntil = Now + 2; }
        void Back() { away = false; wanted = Now; }

        void Hiding()
        {
            if (asked != null || goOn >= 0 || current != null && deck.Busy)
            { if (!away) wanted = Now; return; }   // on the way to the next song
            bool dancing = current != null && !deck.Paused;
            if (moving && !dancing)
                Back();   // paused or over: now the window is needed
            if (dancing != moving)
            { moving = dancing; wanted = Now; }
            if (away || !set.Hides.Value || !dancing)
                return;
            if (over || seeking || search.isFocused || tuning.activeSelf || menu != null || messageUntil > 0)
                wanted = Now;
            if (Now - wanted > 3)
                Away();
        }

        // The eye shows itself when the mouse moves, where the button was that sent the window away
        void Eye()
        {
            bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            Vector3 to = Input.mousePosition;
            if ((to - mouse).sqrMagnitude > 9)
            { mouse = to; if (away && !held) eyeUntil = Now + 2; }   // turning the camera does not count
            bool on = visible && away, at = on && eyeFade.alpha > 0.1f && RectTransformUtility.RectangleContainsScreenPoint(eyeAt, to, null);
            if (at)
                eyeUntil = Now + 0.5f;
            eyeFade.alpha = Mathf.MoveTowards(eyeFade.alpha, on && Now < eyeUntil ? 1 : 0, Time.unscaledDeltaTime * 6);
            bool active = on || eyeFade.alpha > 0;
            if (active)
                eyeAt.position = (small ? barEye : panelEye).position;
            if (eye.activeSelf != active)
                eye.SetActive(active);
            eyeFade.blocksRaycasts = on && eyeFade.alpha > 0.1f;
            if (on && !held)
                over = at;
        }

        public void Update()
        {
            if (!visible && current == null && asked == null && todo == null && (root == null || !root.activeSelf))
                return;
            try
            {
                if (root != null && (root.activeSelf || visible))
                    Show();
                if (!deck.Ready)
                { if (visible) Say("DCM is not ready yet"); return; }
                Action now = todo;
                todo = null;
                if (now != null)
                    now();
                if (current != null && (!deck.Playing || deck.Label != current))
                { current = null; if (asked == null) Stage(null); Refresh(); }   // it ended, or DCM's own window took over
                if (asked != null && Now >= askedAt)
                {
                    // Converting takes a second. The game, and the song before, go on meanwhile.
                    if (!wished)
                    { deck.Prepare(asked); wished = true; ahead = asked; }
                    if (deck.Prepared || Now > askedAt + 10)
                        Start();
                }
                if (goOn >= 0 && !deck.Busy)
                {
                    if (current != null)
                    { deck.Seek(goOn); if (goOnPaused) deck.Pause(); Refresh(); }
                    goOn = -1;
                }
                if (seekTo >= 0 && !deck.Busy && !Input.GetMouseButton(0))
                { if (current != null) deck.Seek(seekTo); seekTo = -1; seeking = false; }
                // Just before DCM would end or repeat the song itself
                if (asked == null && goOn < 0 && current != null && (set.Next.Value || set.Again.Value) && !deck.Paused && !seeking && deck.Length > 1 && deck.Time >= deck.Length - 0.15f)
                { if (set.Again.Value) Play(chosen, cameraIndex); else Step(1, 0); }
                Ahead();
                if (visible)
                { Hiding(); Progress(); ShowView(); }
            }
            catch (Exception ex) { current = null; asked = null; goOn = seekTo = -1; seeking = false; Say("Something went wrong, see LogOutput.log"); error(ex.ToString()); }
        }

        // The next song is made while this one plays, so it can start at once
        void Ahead()
        {
            if (current == null || asked != null || goOn >= 0 || deck.Busy)
                return;
            Track n = Neighbour(1);
            if (n != neighbour)
            { neighbour = n; neighbourSince = Now; }
            if (n == null || n == ahead || Now < settled + 1.5f || Now - neighbourSince < 1.5f)
                return;   // not for every letter of a search
            ahead = n;
            deck.Prepare(n);
        }

        // For the keys: work without the window too, once it was open
        public void Command(int step) { if (loaded && deck.Ready) todo = () => { if (step == 0) PlayOrPause(); else Step(step); }; }

        void Show()
        {
            bool seen = visible && !away;
            if (seen && !root.activeSelf)
                root.SetActive(true);
            fade.blocksRaycasts = seen;
            fade.alpha = Mathf.MoveTowards(fade.alpha, seen ? 1 : 0, Time.unscaledDeltaTime * 8);
            float scale = 0.97f + 0.03f * fade.alpha;
            panel.localScale = bar.localScale = new Vector3(scale, scale, 1);
            if (!seen)
                over = false;
            Eye();
            if (!seen && fade.alpha == 0)
            { if (root.activeSelf) root.SetActive(false); if (!visible && eye.activeSelf) eye.SetActive(false); return; }
            if (EventSystem.current == null)
                new GameObject("DcmPlay events", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(root.transform.parent, false);

            // A button held down stays with whoever got it first
            bool held = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            if (seen && !held)
                over = RectTransformUtility.RectangleContainsScreenPoint(small ? bar : panel, Input.mousePosition, null);
            // Typing a name is not a shortcut
            if (search.isFocused && !held && Input.anyKey)
                Input.ResetInputAxes();
            if (messageUntil > 0 && Time.unscaledTime > messageUntil)
            { messageUntil = 0; Refresh(); }
        }

        // ---------------------------------------------------------------- songs

        void Load(bool again)
        {
            if (!loaded)
            {
                foreach (string f in File.Exists(set.Favourites) ? File.ReadAllLines(set.Favourites) : new string[0])
                    favourites.Add(f);
                foreach (string f in File.Exists(set.Cameras) ? File.ReadAllLines(set.Cameras) : new string[0])
                    cameras.Add(f);
            }
            all = deck.Tracks(again);
            loaded = true;
            string label = current ?? (chosen != null ? chosen.Labels[cameraIndex] : deck.Label);
            chosen = about = ahead = neighbour = null;
            cameraIndex = 0;
            foreach (Track t in all)
            if (t.Labels.Contains(label))
            { chosen = t; cameraIndex = t.Labels.IndexOf(label); break; }
            if (chosen == null && all.Count > 0)
                chosen = all[0];
            if (chosen != null && current == null)
                cameraIndex = Last(chosen);
            if (set.List.Value != "" && !all.Exists(t => t.List == set.List.Value))
                set.List.Value = "";   // the file is gone
            if (again)
            { Say("Rescanned: " + all.Count + " songs"); covers.Clear(); foreach (Row r in rows) r.Track = null; }
            Filter();
        }

        bool Liked(Track t) { return favourites.Contains(t.Labels[0]); }

        void Like(Track t)
        {
            if (!favourites.Remove(t.Labels[0]))
                favourites.Add(t.Labels[0]);
            var lines = new List<string>(favourites);
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(set.Favourites, lines.ToArray());
            if (onlyLiked)
                Filter();
            else
                Refresh();
        }

        // The version that was used last
        int Last(Track t)
        {
            for (int i = 1; i < t.Labels.Count; i++)
            if (cameras.Contains(t.Labels[i]))
                return i;
            return 0;
        }

        void Remember(Track t, int camera)
        {
            foreach (string l in t.Labels)
                cameras.Remove(l);
            if (camera > 0)
                cameras.Add(t.Labels[camera]);
            var lines = new List<string>(cameras);
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(set.Cameras, lines.ToArray());
        }

        static bool Theirs(Track t) { return t.List.StartsWith("PluginSongList", StringComparison.OrdinalIgnoreCase); }

        // All lists: without those that come with DCM, unless there are no others or they are wanted
        List<Track> In(string name)
        {
            if (name != "")
                return all.FindAll(t => t.List == name);
            List<Track> own = set.Theirs.Value ? all : all.FindAll(t => !Theirs(t));
            return own.Count > 0 ? own : all;
        }

        int Compare(Track a, Track b)
        {
            int by = 0;
            if (set.Order.Value == Order.Artist)
            {
                by = (a.Artist == "").CompareTo(b.Artist == "");   // unknown ones last
                if (by == 0)
                    by = string.Compare(a.Artist, b.Artist, StringComparison.OrdinalIgnoreCase);
            }
            if (by == 0)
                by = string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
            return by != 0 ? by : a.Number.CompareTo(b.Number);
        }

        void Sort()
        {
            set.Order.Value = (Order)(((int)set.Order.Value + 1) % 3);
            Filter();
            Say(set.Order.Value == Order.AsListed ? "Sorted as in the song list" : set.Order.Value == Order.Title ? "Sorted by title" : "Sorted by artist");
        }

        void Mix()
        {
            mixed = new List<Track>(shown.Count > 0 ? shown : listed);
            for (int i = mixed.Count - 1; i > 0; i--)
            { int k = random.Next(i + 1); Track t = mixed[i]; mixed[i] = mixed[k]; mixed[k] = t; }
            if (chosen != null && mixed.Remove(chosen))
                mixed.Insert(0, chosen);
        }

        void Filter()
        {
            string s = search.text.Trim(), name = set.List.Value;
            listed = In(name);
            if (set.Order.Value != Order.AsListed)
            { listed = new List<Track>(listed); listed.Sort(Compare); }
            shown = listed.FindAll(t => (!onlyLiked || Liked(t)) && t.Matches(s));
            if (set.Shuffle.Value)
                Mix();
            sortIcon.color = set.Order.Value == Order.AsListed ? dim : accent;
            count.text = listed.Count + " songs";
            Fit(listName, name == "" ? "All lists" : name, 156);
            content.sizeDelta = new Vector2(0, shown.Count * RowHeight);
            scroll.verticalNormalizedPosition = 1;
            empty.text = shown.Count > 0 ? "" : s != "" ? "No matching songs" : onlyLiked ? "Click a heart to keep a song here" : "No songs yet";
            for (int i = 0; i < chips.Count; i++)
            { bool on = i == 1 == onlyLiked; chips[i].color = on ? accent : raised; chipTexts[i].color = on ? Color.white : dim; }
            Refresh();
        }

        static float Now { get { return Time.realtimeSinceStartup; } }

        // Shows the song at once and starts it a little later. Of several quick clicks only the last song is started.
        void Play(Track track, int camera, float wait = 0, bool keep = false)
        {
            if (track == null)
                return;
            string obstacle = deck.Obstacle;
            if (obstacle != null)
            { Say(obstacle); return; }
            keepPlace = keep && current != null && (asked == null || keepPlace);
            chosen = asked = about = track;
            cameraIndex = camera;
            shownTime = -1;
            wished = false;
            askedAt = Now + wait;
            Say("Loading…");
            Refresh();
        }

        void Start()
        {
            Track track = asked;
            asked = null;
            string obstacle = deck.Obstacle;
            if (obstacle != null)
            { Say(obstacle); return; }
            goOn = keepPlace && deck.Playing ? goOn >= 0 ? goOn : deck.Time : -1;
            goOnPaused = goOn >= 0 && deck.Paused;
            seekTo = -1;
            seeking = false;
            Stage(track);
            current = deck.Play(track.Labels[cameraIndex]) ? track.Labels[cameraIndex] : null;
            messageUntil = 0;
            if (current == null)
            { goOn = -1; Say("DCM could not play it, see LogOutput.log"); }
            settled = Now + 0.4f;
            Refresh();
        }

        void Stage(Track t)
        {
            if (set.Stages == null)
                return;
            try
            { if (t == null) set.Stages.Back(); else set.Stages.Put(t.Labels[0]); }
            catch (Exception ex) { error("The room could not be changed: " + ex); }
        }

        // Clicks made while the song was loading arrive all at once afterwards. They were not meant as pause.
        void PlayOrPause()
        {
            if (asked != null || current != null && Now < settled)
                return;
            if (current == null)
            { Play(chosen, cameraIndex); return; }
            if (deck.Busy || goOn >= 0)
                return;
            deck.Pause();
            settled = Now + 0.25f;   // a double click is one click
            Refresh();
        }

        // Neighbour in the list as it is shown now
        void Step(int by, float wait = 0.3f)
        {
            Track t = Neighbour(by);
            if (t != null)
                Play(t, Last(t), wait);
        }

        Track Neighbour(int by)
        {
            List<Track> list = set.Shuffle.Value ? mixed : shown.Count > 0 ? shown : listed;
            if (list.Count == 0)
                return null;
            int at = list.IndexOf(chosen);
            return list[at < 0 ? 0 : (at + by + list.Count) % list.Count];
        }

        void NextCamera()
        {
            if (chosen == null || chosen.Labels.Count < 2)
                return;
            int to = (cameraIndex + 1) % chosen.Labels.Count;
            Remember(chosen, to);
            if (current == null && asked == null)
            { cameraIndex = to; Refresh(); }
            else
                Play(chosen, to, 0.3f, true);
        }

        // ---------------------------------------------------------------- what is on screen

        void Say(string text)
        {
            messageUntil = Time.unscaledTime + 4;
            foreach (Deck d in decks)
            { d.Info.color = accent; Fit(d.Info, text, d.Width); }
        }

        void Refresh()
        {
            if (root == null)
                return;
            foreach (Deck d in decks)
            {
                Fit(d.Title, chosen == null ? "No song selected" : chosen.Title, d.Width);
                if (messageUntil == 0)
                { d.Info.color = dim; Fit(d.Info, chosen == null ? "" : chosen.Line, d.Width); }
                Paint(d.Art, chosen);
                d.Play.sprite = Shapes.Icon(current != null && !deck.Paused ? "pause" : "play");
                d.Next.sprite = Shapes.Icon(set.Again.Value ? "again" : "queue");
                d.Next.color = set.Next.Value || set.Again.Value ? accent : dim;
                if (d.Shuffle != null)
                    d.Shuffle.color = set.Shuffle.Value ? accent : dim;
                if (d.CameraButton != null)
                {
                    d.CameraButton.SetActive(chosen != null && chosen.Labels.Count > 1);
                    if (chosen != null)
                        Fit(d.Camera, Version(chosen, cameraIndex), 188);
                }
            }
            ShowTuning();
            Rows();
        }

        // "Camera 2/3 · 000MMD", without a name when it is not known
        static string Version(Track t, int i)
        {
            string name = t.ManyCameras ? t.CameraName(i) : t.Cameras[i];
            return (t.ManyCameras ? "Camera " : "Version ") + (i + 1) + "/" + t.Labels.Count + (name == "" ? "" : "  ·  " + name);
        }

        // Only as many rows as fit exist; scrolling gives them other songs
        void Rows()
        {
            int first = Mathf.Max(0, (int)(content.anchoredPosition.y / RowHeight));
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                int at = first + i;
                bool used = at < shown.Count;
                if (r.Rect.gameObject.activeSelf != used)
                    r.Rect.gameObject.SetActive(used);
                if (!used)
                { r.Track = null; continue; }
                r.Rect.anchoredPosition = new Vector2(0, -at * RowHeight);
                Track t = shown[at];
                bool playing = current != null && t == chosen;
                r.Back.color = playing ? new Color(accent.r, accent.g, accent.b, 0.16f) : t == chosen ? raised : clear;
                r.Title.color = playing ? accent : bright;
                bool liked = Liked(t);
                r.Heart.sprite = Shapes.Icon(liked ? "heart" : "heartline");
                r.Heart.color = liked ? accent : new Color(dim.r, dim.g, dim.b, 0.55f);
                r.More.color = tweaks[t.Labels[Last(t)]].Default ? new Color(dim.r, dim.g, dim.b, 0.55f) : accent;
                if (r.Track == t)
                    continue;
                r.Track = t;
                string info = t.Line;
                Fit(r.Title, t.Title, 300);
                Fit(r.Info, info, 300);
                r.Title.rectTransform.anchoredPosition = new Vector2(62, info == "" ? -15.5f : -6.5f);   // alone: in the middle
                Paint(r.Art, t);
            }
        }

        void Progress()
        {
            float length = current != null ? deck.Length : 0, time = seeking ? seekTo : current != null ? deck.Time : 0;
            if (Mathf.Abs(time - shownTime) < 0.2f)
                return;
            shownTime = time;
            setting = true;
            foreach (Deck d in decks)
            {
                d.Slider.maxValue = Mathf.Max(length, 1);
                d.Slider.value = time;
                if (d.Now == null)
                    continue;
                d.Now.text = Clock(time);
                d.End.text = Clock(length);
            }
            setting = false;
        }

        static string Clock(float s) { return (int)s / 60 + ":" + ((int)s % 60).ToString("00"); }

        void Paint(Art art, Track t)
        {
            Texture2D picture = t == null ? null : Cover(t);
            art.Picture.texture = picture;
            art.Picture.gameObject.SetActive(picture != null);
            art.Mask.enabled = picture != null;
            art.Letter.text = t == null || picture != null ? "" : FirstLetter(t.Title);
            uint hash = 2166136261;
            if (t != null)
            foreach (char c in t.Title)
                hash = (hash ^ c) * 16777619;
            art.Box.color = t == null ? line : picture != null ? Color.white : Color.HSVToRGB(hash % 360 / 360f, 0.45f, 0.62f);
            if (picture == null)
                return;
            // Fill the square, cut the longer side
            float w = picture.width, h = picture.height, side = Mathf.Min(w, h);
            art.Picture.uvRect = new Rect((1 - side / w) / 2, (1 - side / h) / 2, side / w, side / h);
        }

        static string FirstLetter(string s)
        {
            foreach (char c in s)
            if (char.IsLetterOrDigit(c))
                return char.ToUpperInvariant(c).ToString();
            return "";
        }

        Texture2D Cover(Track t)
        {
            Texture2D picture;
            if (covers.TryGetValue(t.Labels[0], out picture))
                return picture;
            string file = deck.Cover(t);
            if (file != null)
            {
                picture = new Texture2D(2, 2, TextureFormat.RGB24, true) { hideFlags = HideFlags.HideAndDontSave };
                if (!picture.LoadImage(File.ReadAllBytes(file), true))
                    picture = null;
            }
            return covers[t.Labels[0]] = picture;
        }

        // Shortens a text that is too long for its place. Measured on the side: a text that is set piece by piece reaches translators piece by piece.
        static void Fit(Text text, string s, float width)
        {
            if (Wide(text, s) > width)
            {
                int low = 0, high = s.Length;
                while (low < high)
                {
                    int middle = (low + high + 1) / 2;
                    if (Wide(text, s.Substring(0, middle).TrimEnd() + "…") <= width)
                        low = middle;
                    else
                        high = middle - 1;
                }
                s = s.Substring(0, low).TrimEnd() + "…";
            }
            text.text = s;
        }

        static float Wide(Text text, string s) { return text.cachedTextGeneratorForLayout.GetPreferredWidth(s, text.GetGenerationSettings(Vector2.zero)) / text.pixelsPerUnit; }

        // ---------------------------------------------------------------- building it, once

        static Color Hex(int rgb, float a = 1) { return new Color((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a); }

        static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)   // from the top left corner
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }

        static Image Picture(Transform parent, string name, float x, float y, float w, float h, Sprite sprite, Color color, bool clicks = false)
        {
            Image i = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
            i.sprite = sprite;
            i.color = color;
            i.raycastTarget = clicks;
            if (sprite != null && sprite.border != Vector4.zero)
                i.type = Image.Type.Sliced;
            return i;
        }

        Text Label(Transform parent, float x, float y, float w, float h, int size, Color color, bool strong = false, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            // XUnity.AutoTranslator leaves objects with this name alone: song titles stay as they are
            Text t = Rect(parent, "text XUAIGNORE", x, y - size * 0.1f, w, h).gameObject.AddComponent<Text>();
            t.font = strong ? bold : font;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.raycastTarget = false;
            t.supportRichText = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static void Clicks(Image target, UnityAction action)
        {
            target.raycastTarget = true;
            Button b = target.gameObject.AddComponent<Button>();
            b.targetGraphic = target;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(action);
        }

        // An icon that lights up under the mouse
        Image IconButton(Transform parent, string icon, float x, float y, float size, float iconSize, Color color, Action action)
        {
            Image area = Picture(parent, icon, x, y, size, size, Shapes.Box(10), Color.white);
            Clicks(area, () => todo = action);
            area.GetComponent<Button>().colors = Glow(0.09f, 0.18f);
            string tip;
            if (tips.TryGetValue(icon, out tip))
                area.gameObject.AddComponent<Hover>().On = on => Hint(on ? area.rectTransform : null, tip);
            return Picture(area.transform, "icon", (size - iconSize) / 2, (size - iconSize) / 2, iconSize, iconSize, Shapes.Icon(icon), color);
        }

        static readonly Dictionary<string, string> tips = new Dictionary<string, string>
        {
            { "dots", "More" }, { "eye", "Hide the window" }, { "down", "Small bar" }, { "up", "Song window" }, { "close", "Close, the dance goes on" }, { "sort", "Sort" }, { "heartline", "Favorite" },
            { "shuffle", "Shuffle" }, { "stop", "Stop" }, { "previous", "Previous song" }, { "next", "Next song" }, { "queue", "When a song ends" }
        };

        RectTransform hinted;
        void Hint(RectTransform at, string text)
        {
            if (hint == null || at == null && hinted == null)
                return;
            hinted = at;
            hint.gameObject.SetActive(at != null);
            if (at == null)
                return;
            hintText.text = text;
            float w = Wide(hintText, text) + 20;
            hint.sizeDelta = hint.GetChild(0).GetComponent<RectTransform>().sizeDelta = hintText.rectTransform.sizeDelta = new Vector2(w, 26);
            var area = (RectTransform)root.transform;
            Vector2 p = area.InverseTransformPoint(at.TransformPoint(at.rect.center));
            Vector2 half = area.rect.size / 2;
            hint.anchoredPosition = new Vector2(Mathf.Clamp(p.x + half.x - w / 2, 4, area.rect.width - w - 4), p.y - half.y + at.rect.height / 2 + 32);
            hint.SetAsLastSibling();
        }

        Art NewArt(Transform parent, float x, float y, float size, int letter)
        {
            var a = new Art { Box = Picture(parent, "art", x, y, size, size, Shapes.Box(9), line) };
            a.Mask = a.Box.gameObject.AddComponent<Mask>();
            a.Letter = Label(a.Box.transform, 0, 0, size, size, letter, new Color(1, 1, 1, 0.9f), true, TextAnchor.MiddleCenter);
            a.Picture = Rect(a.Box.transform, "picture", 0, 0, size, size).gameObject.AddComponent<RawImage>();
            a.Picture.raycastTarget = false;
            return a;
        }

        Slider NewSlider(Transform parent, float x, float y, float w, bool handle)
        {
            RectTransform r = Rect(parent, "time", x, y, w, 16);
            r.gameObject.AddComponent<Image>().color = clear;   // easier to hit than the thin line
            Picture(r, "line", 0, 6, w, 4, Shapes.Box(2), line);
            RectTransform area = Rect(r, "area", 0, 6, w, 4);
            Image fill = Picture(area, "fill", 0, 0, 0, 0, Shapes.Box(2), accent);
            fill.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var s = r.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            if (handle)
            {
                Image knob = Picture(Rect(r, "knobs", 6, 0, w - 12, 16), "knob", 0, 0, 12, 0, Shapes.Box(6), set.Style.Value == Style.Light ? accent : Color.white, true);
                knob.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                knob.rectTransform.sizeDelta = new Vector2(12, -4);
                s.handleRect = knob.rectTransform;
                s.targetGraphic = knob;
            }
            s.transition = Selectable.Transition.None;
            s.navigation = new Navigation { mode = Navigation.Mode.None };
            s.onValueChanged.AddListener(v => { if (setting) return; if (current == null) { shownTime = -1; return; } seekTo = v; seeking = true; });
            return s;
        }

        RectTransform Body(string name, float w, float h, Vector2 corner, Vector2 at, int round = 18)
        {
            RectTransform r = Rect(root.transform, name, 0, 0, w, h);
            r.anchorMin = r.anchorMax = r.pivot = corner;
            r.anchoredPosition = at;
            Picture(r, "shadow", -24, -18, w + 48, h + 48, Shapes.Box(round, 24), new Color(0, 0, 0, 0.45f * shade));
            Picture(r, "back", 0, 0, w, h, Shapes.Box(round), back, true);
            return r;
        }

        void Drag(RectTransform handle, RectTransform target)
        {
            var t = handle.gameObject.AddComponent<EventTrigger>();
            var e = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
            e.callback.AddListener(d =>
            {
                Move(target, target.anchoredPosition + ((PointerEventData)d).delta / root.GetComponent<Canvas>().scaleFactor);
            });
            t.triggers.Add(e);
            e = new EventTrigger.Entry { eventID = EventTriggerType.EndDrag };
            e.callback.AddListener(d => Stay());
            t.triggers.Add(e);
        }

        void Move(RectTransform target, Vector2 to)
        {
            Vector2 area = ((RectTransform)root.transform).rect.size, size = target.rect.size, a = target.anchorMin;
            // Never out of the screen: the anchor and the pivot are the same corner
            to.x = Mathf.Clamp(to.x, -a.x * (area.x - size.x), (1 - a.x) * (area.x - size.x));
            to.y = Mathf.Clamp(to.y, -a.y * (area.y - size.y), (1 - a.y) * (area.y - size.y));
            target.anchoredPosition = to;
        }

        // Where the window was left, also for the next time the game runs
        void Stay()
        {
            Vector2 p = panel.anchoredPosition, b = bar.anchoredPosition;
            set.Place.Value = string.Join(" ", Array.ConvertAll(new[] { p.x, p.y, b.x, b.y, small ? 1 : 0 }, v => Mathf.RoundToInt(v).ToString(CultureInfo.InvariantCulture)));
        }

        void Return()
        {
            string[] c = set.Place.Value.Split(' ');
            var v = new int[5];
            if (c.Length != 5)
                return;
            for (int i = 0; i < 5; i++)
            if (!int.TryParse(c[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]))
                return;
            Canvas.ForceUpdateCanvases();
            Move(panel, new Vector2(v[0], v[1]));
            Move(bar, new Vector2(v[2], v[3]));
            Small(v[4] == 1);
        }

        void Small(bool on) { CloseLists(); small = on; panel.gameObject.SetActive(!on); bar.gameObject.SetActive(on); over = false; }

        // Everything is made again in the other colours and goes on where it was
        void Restyle()
        {
            set.Style.Value = set.Style.Value == Style.Light ? Style.Dark : Style.Light;
            string words = search.text;
            Vector2 p = panel.anchoredPosition, b = bar.anchoredPosition, at = content.anchoredPosition;
            bool bySide = small, open = tuning.activeSelf;
            float alpha = fade.alpha;
            CloseLists();
            GameObject old = root.transform.parent.gameObject;
            old.SetActive(false);
            UnityEngine.Object.Destroy(old);
            rows.Clear();
            chips.Clear();
            chipTexts.Clear();
            decks.Clear();
            shownTime = -1;
            Build();
            fade.alpha = alpha;
            panel.anchoredPosition = p;
            bar.anchoredPosition = b;
            search.text = words;
            Small(bySide);
            tuning.SetActive(open);
            content.anchoredPosition = at;
            Refresh();
        }

        void Build()
        {
            Dress(set.Style.Value);
            if (font == null)
                font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Yu Gothic UI", "Meiryo", "Microsoft YaHei UI", "Malgun Gothic", "Arial" }, 16);
            if (bold == null)
                bold = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Semibold", "Yu Gothic UI Semibold", "Meiryo", "Microsoft YaHei UI", "Malgun Gothic", "Arial" }, 16);
            var holder = new GameObject("DcmPlay");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            root = new GameObject("window", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            root.transform.SetParent(holder.transform, false);
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            fade = root.GetComponent<CanvasGroup>();
            fade.alpha = 0;

            const float w = 480, h = 800, inner = w - Gap * 2;
            panel = Body("panel", w, h, new Vector2(1, 0.5f), new Vector2(-40, 0));
            Image header = Picture(panel, "header", 0, 0, w, 68, null, clear, true);
            Drag(header.rectTransform, panel);
            Label(panel, Gap, 13, 200, 28, 21, bright, true).text = "DCM Play";
            count = Label(panel, Gap, 38, 220, 18, 13, dim);
            Image settings = null;
            settings = IconButton(panel, "dots", w - Gap - 150, 17, 36, 20, dim, () => ShowSettings(settings));
            panelEye = (RectTransform)IconButton(panel, "eye", w - Gap - 112, 17, 36, 20, dim, Away).transform.parent;
            IconButton(panel, "down", w - Gap - 74, 17, 36, 20, dim, () => { Small(true); Stay(); });
            IconButton(panel, "close", w - Gap - 36, 17, 36, 18, dim, Toggle);

            Image box = Picture(panel, "search", Gap, 74, inner, 40, Shapes.Box(12), raised, true);
            Picture(box.transform, "icon", 13, 11, 18, 18, Shapes.Icon("search"), dim);
            search = box.gameObject.AddComponent<InputField>();
            search.textComponent = Label(box.transform, 42, 0, inner - 56, 40, 15, bright);
            Text words = Label(box.transform, 42, 0, inner - 56, 40, 15, dim);
            words.text = "Search songs";
            search.textComponent.horizontalOverflow = HorizontalWrapMode.Wrap;
            search.placeholder = words;
            search.customCaretColor = true;
            search.caretColor = accent;
            search.selectionColor = new Color(accent.r, accent.g, accent.b, 0.35f);
            search.transition = Selectable.Transition.None;
            search.navigation = new Navigation { mode = Navigation.Mode.None };
            search.onValueChanged.AddListener(s => { if (loaded) Filter(); });

            float x = Gap;
            foreach (string name in new[] { "All", "Favorites" })
            {
                int id = chips.Count;
                Image chip = Picture(panel, "chip", x, 126, 88, 30, Shapes.Box(15), raised);
                Text t = Label(chip.transform, 0, 0, 88, 30, 13, dim, true, TextAnchor.MiddleCenter);
                t.text = name;
                Clicks(chip, () => todo = () => { onlyLiked = id == 1; Filter(); });
                chips.Add(chip);
                chipTexts.Add(t);
                x += 96;
            }
            float wide = w - Gap - x - 42;
            Image which = Picture(panel, "which list", x, 126, wide, 30, Shapes.Box(15), raised);
            Clicks(which, () => todo = ShowLists);
            listName = Label(which.transform, 14, 0, 156, 30, 13, bright);
            sortIcon = IconButton(panel, "sort", w - Gap - 36, 123, 36, 20, dim, Sort);
            Picture(which.transform, "icon", wide - 28, 7, 16, 16, Shapes.Icon("down"), dim);

            const float top = 168, view = 440;
            RectTransform area = Rect(panel, "list", Gap - 8, top, inner + 16, view);
            area.gameObject.AddComponent<Image>().color = clear;
            area.gameObject.AddComponent<RectMask2D>();
            content = Rect(area, "songs", 0, 0, 0, 0);
            content.anchorMax = new Vector2(1, 1);
            scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = area;
            scroll.horizontal = false;
            scroll.scrollSensitivity = RowHeight;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.decelerationRate = 0.05f;
            for (int i = 0; i < (int)(view / RowHeight) + 2; i++)
                rows.Add(NewRow(inner + 8));
            RectTransform track = Rect(area, "scrollbar", inner + 11, 0, 4, view);
            Image grip = Picture(track, "grip", 0, 0, 0, 0, Shapes.Box(2), Lit(0.22f), true);
            grip.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            Scrollbar sb = track.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = grip.rectTransform;
            sb.targetGraphic = grip;
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.verticalScrollbar = sb;
            scroll.onValueChanged.AddListener(v => Rows());
            empty = Label(panel, Gap, top, inner, 160, 14, dim, false, TextAnchor.MiddleCenter);

            // Lower part
            Transform low = Picture(panel, "playing", 8, h - 180, w - 16, 172, Shapes.Box(14), raised, true).transform;
            const float lw = w - 16;
            var d = new Deck { Width = 356, Art = NewArt(low, 14, 14, 52, 24) };
            d.Title = Label(low, 78, 15, d.Width, 26, 16, bright, true);
            d.Info = Label(low, 78, 41, d.Width, 20, 13, dim);
            d.Slider = NewSlider(low, 14, 71, lw - 28, true);
            d.Now = Label(low, 14, 90, 60, 18, 12, dim);
            d.End = Label(low, lw - 74, 90, 60, 18, 12, dim, false, TextAnchor.MiddleRight);
            Buttons(low, d, lw / 2, 116);
            d.Shuffle = IconButton(low, "shuffle", lw / 2 - 132, 122, 36, 20, dim, () => { set.Shuffle.Value = !set.Shuffle.Value; Mix(); Say(set.Shuffle.Value ? "Shuffle: on" : "Shuffle: off"); Refresh(); });
            IconButton(low, "stop", 10, 122, 36, 20, dim, () => { asked = null; goOn = -1; messageUntil = 0; deck.Stop(); current = null; Stage(null); Refresh(); });
            tuneIcon = IconButton(low, "dots", lw - 46, 122, 36, 20, dim, () => ShowSong(chosen, tuneIcon));
            Image cam = Picture(low, "camera", lw / 2 - 115, 90, 230, 22, Shapes.Box(11), line);
            Clicks(cam, () => todo = NextCamera);
            Picture(cam.transform, "icon", 10, 3, 16, 16, Shapes.Icon("camera"), accent);
            d.Camera = Label(cam.transform, 32, 0, 188, 22, 12, bright);
            d.CameraButton = cam.gameObject;
            decks.Add(d);

            BuildTuning(h);

            // Bar
            const float bw = 440, bh = 56;
            bar = Body("bar", bw, bh, new Vector2(0.5f, 0), new Vector2(0, 24), 16);
            Image grab = Picture(bar, "grab", 0, 0, 194, bh, null, clear, true);
            Drag(grab.rectTransform, bar);
            d = new Deck { Width = 138, Art = NewArt(bar, 10, 9, 34, 16) };
            d.Title = Label(bar, 53, 9, d.Width, 18, 13, bright, true);
            d.Info = Label(bar, 53, 27, d.Width, 16, 11, dim);
            Buttons(bar, d, 254, 8, 0.72f);
            barEye = (RectTransform)IconButton(bar, "eye", 350, 12, 26, 16, dim, Away).transform.parent;
            IconButton(bar, "up", 378, 12, 26, 14, dim, () => { Small(false); Stay(); });
            IconButton(bar, "close", 406, 12, 26, 13, dim, Toggle);
            d.Slider = NewSlider(bar, 14, 42, bw - 28, false);
            decks.Add(d);

            hint = Rect(root.transform, "hint", 0, 0, 60, 26);
            Picture(hint, "back", 0, 0, 60, 26, Shapes.Box(9), Hex(0x2B2533, 0.98f));
            hintText = Label(hint, 0, 0, 60, 26, 12, Color.white, false, TextAnchor.MiddleCenter);
            hintText.rectTransform.anchoredPosition = Vector2.zero;
            hint.gameObject.SetActive(false);
            hinted = null;

            // The eye that brings it back has a canvas of its own: the rest is switched off
            eye = new GameObject("eye", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            eye.transform.SetParent(holder.transform, false);
            canvas = eye.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30001;
            CanvasScaler second = eye.GetComponent<CanvasScaler>();
            second.uiScaleMode = scaler.uiScaleMode;
            second.referenceResolution = scaler.referenceResolution;
            second.matchWidthOrHeight = 1;
            eyeFade = eye.GetComponent<CanvasGroup>();
            eyeFade.alpha = 0;
            Image spot = Picture(eye.transform, "show", 0, 0, 36, 36, Shapes.Box(18), back);
            eyeAt = spot.rectTransform;
            eyeAt.pivot = new Vector2(0.5f, 0.5f);
            Clicks(spot, () => todo = Back);
            Picture(spot.transform, "icon", 9, 9, 18, 18, Shapes.Icon("eye"), bright);
            eye.SetActive(false);
            Small(false);
            Filter();
        }

        // All lists, or one of them: big lists stay out of the way
        void ShowLists()
        {
            if (menu != null)
            { CloseLists(); return; }
            var names = new List<string> { "" };
            foreach (Track t in all)
            if (!names.Contains(t.List))
                names.Add(t.List);
            const float height = 34, width = 300;
            float w = panel.rect.width, view = Mathf.Min(names.Count, 12) * height;
            Image cover = Picture(panel, "lists", 0, 0, w, panel.rect.height, null, clear);   // a click elsewhere closes it
            menu = cover.gameObject;
            Clicks(cover, () => todo = CloseLists);
            Picture(menu.transform, "shadow", w - Gap - width - 24, 142, width + 48, view + 60, Shapes.Box(14, 24), new Color(0, 0, 0, 0.6f * shade));
            Picture(menu.transform, "back", w - Gap - width, 160, width, view + 12, Shapes.Box(14), line, true);
            RectTransform area = Rect(menu.transform, "area", w - Gap - width + 6, 166, width - 12, view);
            area.gameObject.AddComponent<Image>().color = clear;
            area.gameObject.AddComponent<RectMask2D>();
            RectTransform items = Rect(area, "items", 0, 0, width - 12, names.Count * height);
            ScrollRect s = area.gameObject.AddComponent<ScrollRect>();
            s.content = items;
            s.viewport = area;
            s.horizontal = false;
            s.scrollSensitivity = height;
            s.movementType = ScrollRect.MovementType.Clamped;
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                bool on = name == set.List.Value;
                Image item = Picture(items, "list", 0, i * height, width - 12, height, Shapes.Box(9), Color.white);
                Clicks(item, () => todo = () => { set.List.Value = name; CloseLists(); Filter(); });
                item.GetComponent<Button>().colors = Glow(0.09f, 0.18f);
                Fit(Label(item.transform, 10, 0, 220, height, 13, on ? accent : bright, on), name == "" ? "All lists" : name, 220);
                Label(item.transform, width - 72, 0, 50, height, 12, dim, false, TextAnchor.MiddleRight).text = In(name).Count.ToString();
            }
        }

        // ---------------------------------------------------------------- small menus

        sealed class Choice { public string Text; public bool Chosen; public ConfigEntry<bool> Switch; public Action Do; }

        // Beside the button it belongs to, inside the window
        void Menu(Image button, List<Choice> choices, float width)
        {
            CloseLists();
            const float height = 36;
            float w = panel.rect.width, h = panel.rect.height, view = choices.Count * height + 12;
            var area = button.transform.parent as RectTransform;
            Vector2 p = panel.InverseTransformPoint(area.TransformPoint(area.rect.center));
            float x = Mathf.Clamp(p.x + w + 18 - width, 12, w - width - 12), y = h / 2 - p.y + 20;
            if (y + view > h - 12)
                y -= view + 40;
            Image cover = Picture(panel, "menu", 0, 0, w, h, null, clear);
            menu = cover.gameObject;
            Clicks(cover, () => todo = CloseLists);
            Picture(menu.transform, "shadow", x - 24, y - 18, width + 48, view + 48, Shapes.Box(14, 24), new Color(0, 0, 0, 0.6f * shade));
            Picture(menu.transform, "back", x, y, width, view, Shapes.Box(14), line, true);
            for (int i = 0; i < choices.Count; i++)
            {
                Choice c = choices[i];
                Image item = Picture(menu.transform, "choice", x + 6, y + 6 + i * height, width - 12, height, Shapes.Box(9), Color.white);
                Clicks(item, () => todo = () => { CloseLists(); if (c.Switch != null) c.Switch.Value = !c.Switch.Value; if (c.Do != null) c.Do(); });
                item.GetComponent<Button>().colors = Glow(0.09f, 0.18f);
                Label(item.transform, 10, 0, width - 80, height, 13, c.Chosen ? accent : bright).text = c.Text;
                if (c.Switch == null)
                    continue;
                bool on = c.Switch.Value;
                Image lever = Picture(item.transform, "switch", width - 12 - 48, 8, 38, 20, Shapes.Box(10), on ? accent : raised);
                Picture(lever.transform, "knob", on ? 21 : 3, 3, 14, 14, Shapes.Box(7), Color.white);
            }
        }

        // For every song
        void ShowSettings(Image button)
        {
            var c = new List<Choice>
            {
                new Choice { Text = set.Style.Value == Style.Light ? "Dark colours" : "Light colours", Do = Restyle },
                new Choice { Text = "Hide while dancing", Switch = set.Hides, Do = Back },
                new Choice { Text = "Fit camera to maid height", Switch = set.Fit }
            };
            if (all.Exists(Theirs) && !all.TrueForAll(Theirs))
                c.Add(new Choice { Text = "Show the songs that came with DCM", Switch = set.Theirs, Do = Filter });
            if (set.Stages != null)
                c.Add(new Choice { Text = "Stage for all songs…", Do = () => ShowStages(null, button) });
            c.Add(new Choice { Text = "Look for new songs", Do = () => Load(true) });
            if (deck is DcmDeck)
                c.Add(new Choice { Text = "Open DCM's own window", Do = deck.ToggleWindow });
            Menu(button, c, 310);
        }

        // For one song
        void ShowSong(Track t, Image button)
        {
            if (t == null)
                return;
            var c = new List<Choice>
            {
                new Choice { Text = "Camera and timing", Do = () => { about = t; tuning.SetActive(true); ShowTuning(); } },
                new Choice { Text = "Song information", Do = () => ShowInfo(t) }
            };
            if (set.Stages != null)
                c.Add(new Choice { Text = "Stage for this song…", Do = () => ShowStages(t, button) });
            string folder = deck.Folder(t);
            if (folder != null)
                c.Add(new Choice { Text = "Open the song's folder", Do = () => Open(folder) });
            Menu(button, c, 220);
        }

        // The room for one song, or for all of them (null)
        void ShowStages(Track t, Image button)
        {
            Stages s = set.Stages;
            string now = t == null ? s.All : s.Of(t.Labels[0]);
            var c = new List<Choice>();
            Action<string, string> add = (background, text) => c.Add(new Choice
            {
                Text = text,
                Chosen = now == background,
                Do = () =>
                {
                    if (t == null)
                        s.All = background;
                    else
                        s.Choose(t.Labels[0], background);
                    if (current != null && (t == null || t == chosen))
                        Stage(chosen);
                }
            });
            add("", t == null ? "The room you are in" : "As for all songs");
            if (t != null)
                add(Stages.Same, "The room you are in");
            foreach (KeyValuePair<string, string> room in Stages.List())
                add(room.Key, room.Value);
            Menu(button, c, 290);
        }

        // Folders, texts and web pages only
        void Open(string what)
        {
            try
            { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(what) { UseShellExecute = true }); }
            catch (Exception ex) { Say("Windows cannot open it"); error("Cannot open " + what + ": " + ex.Message); }
        }

        static string ReadMe(string folder)
        {
            string best = null;
            foreach (string f in folder == null ? new string[0] : Directory.GetFiles(folder))
            {
                string end = Path.GetExtension(f).ToLowerInvariant(), name = Path.GetFileName(f).ToLowerInvariant();
                if (end != ".txt" && end != ".pdf" && end != ".html" && end != ".md" && end != ".rtf")
                    continue;
                foreach (string s in new[] { "read", "\u8aad", "\u8bfb", "\u5fc5", "\u898f\u7d04", "\u8bf4\u660e", "\u8aac\u660e", "\u306f\u3058\u3081", "rule" })
                if (name.Contains(s))
                    return f;
                if (end == ".txt" && best == null)
                    best = f;
            }
            return best;
        }

        static string Files(List<string> files)
        {
            var names = new List<string>();
            foreach (string f in files)
            if (f != "" && !names.Contains(f))
                names.Add(f);
            return string.Join(", ", names.ToArray());
        }

        // Where everything comes from: the names from <info> in the song list, the files are known
        void ShowInfo(Track t)
        {
            CloseLists();
            int version = t == chosen ? cameraIndex : Last(t);
            var lines = new List<KeyValuePair<string, string>>();
            Action<string, string, string> add = (name, who, file) =>
            {
                string s = who == "" ? file : file == "" ? who : who + "  ·  " + file;
                if (s != "")
                    lines.Add(new KeyValuePair<string, string>(name, s));
            };
            Func<string, string> by = key => t.About.ContainsKey(key) ? t.About[key] : "";
            string dance = Files(t.Dances), face = Files(t.Faces), camera = t.CameraFiles[version];
            add("Dance", t.Artist, dance);
            add("Face", by("face"), face == "" ? "" : face == dance ? "in the dance file" : face);
            add("Lips", "", Files(t.Lips));
            add(t.Labels.Count > 1 && t.ManyCameras ? "Camera " + (version + 1) + "/" + t.Labels.Count : "Camera", t.CameraName(version), camera == "" ? "none" : camera);
            add("Music", by("music"), t.Music);
            if (t.Maids > 1)
                add("Maids", "", t.Maids.ToString());
            if (t == chosen && current != null)
                add("Length", "", Clock(deck.Length));
            add("List", "", t.List);
            Tweak k = tweaks[t.Labels[version]];
            if (!k.Default)
                add("Changed", "", "camera " + Mathf.RoundToInt(k.Distance * 100) + "%, " + Mathf.RoundToInt(k.Height * 100) + " cm, " + k.Camera.ToString("0.00", CultureInfo.InvariantCulture) + " s; dance " + k.Time.ToString("0.00", CultureInfo.InvariantCulture) + " s");
            add("Link", "", by("link"));
            add("Note", "", by("note"));

            const float width = 464, step = 24;
            float w = panel.rect.width, h = panel.rect.height, high = 64 + lines.Count * step + 54, y = h - 188 - high;
            Image cover = Picture(panel, "menu", 0, 0, w, h, null, clear);
            menu = cover.gameObject;
            Clicks(cover, () => todo = CloseLists);
            RectTransform box = Rect(menu.transform, "information", 8, y, width, high);
            Picture(box, "shadow", -20, -16, width + 40, high + 36, Shapes.Box(14, 24), new Color(0, 0, 0, 0.6f * shade));
            Picture(box, "back", 0, 0, width, high, Shapes.Box(14), line, true);
            Fit(Label(box, 16, 14, 390, 24, 15, bright, true), t.Title, 390);
            IconButton(box, "close", width - 46, 10, 36, 16, dim, CloseLists);
            for (int i = 0; i < lines.Count; i++)
            {
                Label(box, 16, 52 + i * step, 84, step, 13, dim).text = lines[i].Key;
                Fit(Label(box, 104, 52 + i * step, width - 120, step, 13, bright), lines[i].Value, width - 120);
            }
            float x = 16;
            string folder = deck.Folder(t), read = ReadMe(folder), link = by("link");
            if (folder != null)
                x = Pill(box, x, high - 44, "Open folder", () => Open(folder));
            if (read != null)
                x = Pill(box, x, high - 44, "Read me", () => Open(read));
            if (link.StartsWith("http://") || link.StartsWith("https://"))
                Pill(box, x, high - 44, "Open link", () => Open(link));
        }

        float Pill(Transform parent, float x, float y, string text, Action action)
        {
            Image p = Picture(parent, "pill", x, y, 104, 30, Shapes.Box(15), raised);
            Clicks(p, () => todo = action);
            Label(p.transform, 0, 0, 104, 30, 13, bright, false, TextAnchor.MiddleCenter).text = text;
            return x + 112;
        }

        // ---------------------------------------------------------------- camera and timing of one song

        void BuildTuning(float h)
        {
            const float w = 464, high = 224;
            RectTransform box = Rect(panel, "tuning", 8, h - 188 - high, w, high);
            tuning = box.gameObject;
            Picture(box, "shadow", -20, -16, w + 40, high + 36, Shapes.Box(14, 24), new Color(0, 0, 0, 0.6f * shade));
            Picture(box, "back", 0, 0, w, high, Shapes.Box(14), line, true);
            Label(box, 16, 12, 200, 22, 14, bright, true).text = "Camera and timing";
            tuned = Label(box, 16, 32, 300, 18, 12, dim);
            Image reset = Picture(box, "reset", w - 124, 16, 70, 28, Shapes.Box(14), raised);
            Clicks(reset, () => todo = () => Tune(t => { t.Distance = 1; t.Height = t.Camera = 0; }, t => t.Time = 0));
            Label(reset.transform, 0, 0, 70, 28, 12, bright, false, TextAnchor.MiddleCenter).text = "Reset";
            IconButton(box, "close", w - 46, 12, 36, 16, dim, () => { tuning.SetActive(false); ShowTuning(); });

            distance = Steps(box, 60, "Camera distance", 0.1f, 0.02f, "10", "2", (t, by) => t.Distance = Limit(t.Distance + by, 0.5f, 2), false);
            height = Steps(box, 100, "Camera height", 0.1f, 0.02f, "10", "2", (t, by) => t.Height = Limit(t.Height + by, -1, 1), false);
            time = Steps(box, 140, "Dance after music", 0.5f, 0.05f, ".5", ".05", (t, by) => t.Time = Limit(t.Time + by, -10, 10), true);
            cameraTime = Steps(box, 180, "Camera after dance", 0.5f, 0.05f, ".5", ".05", (t, by) => t.Camera = Limit(t.Camera + by, -10, 10), false);
            tuning.SetActive(false);
        }

        static float Limit(float v, float low, float high) { return Mathf.Round(Mathf.Clamp(v, low, high) * 100) / 100; }

        // name, - big, - small, value, + small, + big
        Text Steps(Transform parent, float y, string name, float big, float small, string bigText, string smallText, Action<Tweak, float> change, bool all)
        {
            const float right = 464 - 16, b = 42;
            Label(parent, 16, y, 160, 34, 13, bright).text = name;
            float[] by = { -big, -small, small, big }, x = { right - 252, right - 206, right - 88, right - 42 };
            string[] text = { "−" + bigText, "−" + smallText, "+" + smallText, "+" + bigText };
            for (int i = 0; i < 4; i++)
            {
                float step = by[i];
                Image k = Picture(parent, "step", x[i], y + 3, b, 28, Shapes.Box(9), raised);
                Clicks(k, () => todo = () => { if (all) Tune(null, t => change(t, step)); else Tune(t => change(t, step), null); });
                Label(k.transform, 0, 0, b, 28, 12, bright, false, TextAnchor.MiddleCenter).text = text[i];
            }
            return Label(parent, right - 160, y, 68, 34, 13, bright, true, TextAnchor.MiddleCenter);
        }

        // The camera belongs to this version of the song, the music to all of them
        void Tune(Action<Tweak> one, Action<Tweak> every)
        {
            if (about == null)
                about = chosen;
            if (about == null)
                return;
            Tweak t = tweaks[about.Labels[AboutCamera]];
            float a = t.Time, b = t.Camera;
            if (one != null)
                one(t);
            if (every != null)
            foreach (string l in about.Labels)
                every(tweaks[l]);
            tweaks.Save();
            if (current != null && about == chosen && (t.Time != a || t.Camera != b))
            { deck.Retime(); shownTime = -1; }
            Refresh();
        }

        int AboutCamera { get { return about == chosen ? cameraIndex : Last(about); } }

        void ShowTuning()
        {
            if (tuning == null)
                return;
            tuneIcon.color = chosen != null && !tweaks[chosen.Labels[cameraIndex]].Default ? accent : dim;
            if (!tuning.activeSelf)
                return;
            if (about == null)
                about = chosen;
            Tweak t = about == null ? new Tweak() : tweaks[about.Labels[AboutCamera]];
            Fit(tuned, about == null ? "" : about.Labels.Count > 1 ? about.Title + "  ·  " + Version(about, AboutCamera) : about.Title, 300);
            Value(distance, Mathf.RoundToInt(t.Distance * 100) + "%", t.Distance != 1);
            Value(height, Mathf.RoundToInt(t.Height * 100).ToString("+0;−0;0") + " cm", t.Height != 0);
            Value(time, t.Time.ToString("+0.00;−0.00;0.00") + " s", t.Time != 0);
            Value(cameraTime, t.Camera.ToString("+0.00;−0.00;0.00") + " s", t.Camera != 0);
        }

        static void Value(Text text, string s, bool changed) { text.text = s; text.color = changed ? accent : bright; }

        void CloseLists() { if (menu != null) UnityEngine.Object.Destroy(menu); menu = null; }

        // previous, play, next, and play on. k: size
        void Buttons(Transform parent, Deck d, float middle, float y, float k = 1)
        {
            float b = 36 * k, p = 48 * k, i = 22 * k, q = 24 * k, down = y + 6 * k;
            IconButton(parent, "previous", middle - 72 * k, down, b, i, bright, () => Step(-1));
            Image play = Picture(parent, "play", middle - p / 2, y, p, p, Shapes.Box((int)(p / 2)), accent);
            Clicks(play, () => todo = PlayOrPause);
            d.Play = Picture(play.transform, "icon", (p - q) / 2, (p - q) / 2, q, q, Shapes.Icon("play"), Color.white);
            IconButton(parent, "next", middle + 36 * k, down, b, i, bright, () => Step(1));
            float right = middle + 96 * k - (k < 1 ? 8 : 0);
            d.Next = IconButton(parent, "queue", right, down, b, 20 * k, dim, AfterSong);
            d.View = IconButton(parent, "camera", k < 1 ? right : middle + 134, down, b, 20 * k, accent, FreeOrHold);
            var at = (RectTransform)d.View.transform.parent;
            var hover = at.gameObject.AddComponent<Hover>();
            hover.On = on => Hint(on ? at : null, deck.CameraFree ? "Back to the song's camera" : "Let go of the camera");
            at.gameObject.SetActive(false);
        }

        // Only while the song is paused: lit, the song holds the camera; not lit, the mouse moves it
        void FreeOrHold()
        {
            if (!deck.CameraChoice)
                return;
            deck.CameraFree = !deck.CameraFree;
            Say(deck.CameraFree ? "Free camera" : "Camera of the song");
        }

        void ShowView()
        {
            bool on = current != null && deck.CameraChoice;
            foreach (Deck d in decks)
            {
                GameObject button = d.View.transform.parent.gameObject;
                d.View.color = deck.CameraFree ? dim : accent;
                if (button.activeSelf == on)
                    continue;
                button.SetActive(on);
                if (d.Width < 200)   // the small bar has one place for both
                    d.Next.transform.parent.gameObject.SetActive(!on);
            }
        }

        // Stop, the next song, this song again
        void AfterSong()
        {
            bool next = !set.Next.Value && !set.Again.Value, again = set.Next.Value && !set.Again.Value;
            set.Next.Value = next;
            set.Again.Value = again;
            Say(next ? "After a song: play the next one" : again ? "After a song: play it again" : "After a song: stop");
            Refresh();
        }

        Row NewRow(float w)
        {
            var r = new Row();
            r.Back = Picture(content, "song", 0, 0, w, RowHeight - 4, Shapes.Box(12), clear);
            r.Rect = r.Back.rectTransform;
            Image light = Picture(r.Rect, "light", 0, 0, w, RowHeight - 4, Shapes.Box(12), Color.white);
            Clicks(light, () => { Track t = r.Track; todo = () => { if (t == chosen && (current != null || asked != null)) PlayOrPause(); else Play(t, Last(t)); }; });
            light.GetComponent<Button>().colors = Glow(0.05f, 0.1f);
            r.Art = NewArt(r.Rect, 8, 7, 42, 19);
            r.Title = Label(r.Rect, 62, 8, 300, 22, 15, bright, true);
            r.Info = Label(r.Rect, 62, 30, 300, 18, 12, dim);
            r.Heart = IconButton(r.Rect, "heartline", w - 82, 10, 36, 20, dim, () => { if (r.Track != null) Like(r.Track); });
            r.More = IconButton(r.Rect, "dots", w - 44, 10, 36, 18, dim, () => ShowSong(r.Track, r.More));
            return r;
        }
    }
}
