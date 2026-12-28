using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Item = SceneEdit.SMenuItem;
using Obj = UnityEngine.Object;

namespace MaidEdit
{
    // AlternativeEditMenuFilter enumerates the actual ButtonEdit children, and the game
    // retains a MenuItemSet for selection/group logic. Virtualize the expensive sprite
    // layer, not the logical list. Keep the grid, collider and selection frame native.
    internal static class Tabs
    {
        const BindingFlags All =
            BindingFlags.Static
            | BindingFlags.Instance
            | BindingFlags.NonPublic
            | BindingFlags.Public;
        delegate void BindIcon(ref Item item);
        static BindIcon bind;
        static ManualLogSource log;
        static bool stream,
            profile;
        static int threshold,
            poolLimit,
            perFrame;
        static double milliseconds;
        static SceneEdit owner;
        static Panel menu,
            colors;
        static Texture2D blank;
        static Sprite placeholder;
        static GameObject stash;
        static readonly Dictionary<GameObject, Slot> slots = new Dictionary<GameObject, Slot>();
        static readonly Dictionary<Texture2D, Image> images = new Dictionary<Texture2D, Image>();

        // Cache only sprites created here. Texture lifetime belongs to SML/the game.
        static readonly LinkedList<Image> unused = new LinkedList<Image>();
        static readonly Dictionary<Item, Image> vanilla = new Dictionary<Item, Image>();
        const int CachedSprites = 256;
        static Build building;

        static HarmonyMethod Hook(string method)
        {
            return new HarmonyMethod(typeof(Tabs).GetMethod(method, All));
        }

        public static void Install(
            Harmony h,
            Assembly sml,
            ConfigFile config,
            ManualLogSource source
        )
        {
            log = source;
            stream = config
                .Bind(
                    "Tabs",
                    "StreamIcons",
                    true,
                    "Virtualize icons in large menu and color grids. Restart after changes."
                )
                .Value;
            profile = config
                .Bind("Tabs", "Profile", true, "Append timing samples to BepinEx/EditTabs.csv.")
                .Value;
            threshold = Math.Max(
                16,
                config
                    .Bind("Tabs", "Threshold", 64, "Minimum source item count for streaming.")
                    .Value
            );
            poolLimit = Math.Max(
                0,
                Math.Min(
                    2048,
                    config
                        .Bind(
                            "Tabs",
                            "PoolLimit",
                            512,
                            "Maximum inactive reusable buttons per grid. 0 disables pooling."
                        )
                        .Value
                )
            );
            milliseconds = Math.Max(
                1,
                Math.Min(
                    16,
                    config
                        .Bind(
                            "Tabs",
                            "BudgetMs",
                            4,
                            "Soft main thread time budget for icons per frame, 1 to 16."
                        )
                        .Value
                )
            );
            perFrame = Math.Max(
                1,
                Math.Min(
                    64,
                    config
                        .Bind("Tabs", "IconsPerFrame", 12, "Maximum icon bindings per frame.")
                        .Value
                )
            );
            if (!stream && !profile)
                return;
            bind = (BindIcon)
                Delegate.CreateDelegate(
                    typeof(BindIcon),
                    sml.GetType("ShortMenuLoader.QuickEdit", true).GetMethod("MenuItemSet", All)
                );
            if (stream)
            {
                foreach (string typeName in new[] { "MenuItemSet", "ColorItemSet" })
                {
                    var type = typeof(SceneEdit).GetNestedType(typeName, All);
                    var ctor = type.GetConstructors(All)[0];
                    var pre = Hook("BeforeButton");
                    pre.priority = Priority.First;
                    h.Patch(
                        ctor,
                        pre,
                        Hook("AfterButton"),
                        Hook("ButtonIL"),
                        Hook("Restore"),
                        null
                    );
                    h.Patch(type.GetMethod("Clear", All), prefix: Hook("Clear"));
                }
            }
            h.Patch(
                typeof(SceneEdit).GetMethod("UpdatePanel_MenuItem", All),
                prefix: Hook("BeginMenu"),
                postfix: Hook("EndPanel")
            );
            h.Patch(
                typeof(SceneEdit).GetMethod("UpdatePanel_ColorSet", All),
                prefix: Hook("BeginColor"),
                postfix: Hook("EndPanel")
            );
            log.LogInfo(
                "Tabs ready: streaming="
                    + stream
                    + ", threshold="
                    + threshold
                    + ", pool="
                    + poolLimit
            );
        }

        static void BeginMenu(SceneEdit __instance, SceneEdit.SPartsType __0, out Panel __state)
        {
            __state =
                __0.m_eType == SceneEditInfo.CCateNameType.EType.Item
                    ? Begin(__instance, false, __0.m_listMenu.Count, __0.m_ePartsType)
                    : null;
        }

        static void BeginColor(SceneEdit __instance, Item __0, out Panel __state)
        {
            __state = null;
            if (__0 != null && __0.m_eColorSetMPN != MPN.null_mpn && __0.m_listColorSet != null)
                __state = Begin(
                    __instance,
                    true,
                    __0.m_listColorSet.Count,
                    __0.m_eColorSetMPN.ToString()
                );
        }

        static Panel Begin(SceneEdit scene, bool color, int count, string category)
        {
            try
            {
                if (owner != scene)
                {
                    Reset();
                    owner = scene;
                }
                Panel panel = color ? colors : menu;
                if (panel == null)
                {
                    string field = color ? "m_Panel_ColorSet" : "m_Panel_MenuItem";
                    object set = typeof(SceneEdit).GetField(field, All).GetValue(scene);
                    var grid = (GameObject)set.GetType().GetField("goGrid", All).GetValue(set);
                    panel = new Panel(grid, color);
                    if (color)
                        colors = panel;
                    else
                        menu = panel;
                }
                panel.Start(count, category);
                return panel;
            }
            catch (Exception ex)
            {
                stream = false;
                log.LogWarning("Tab fallback: " + ex);
                return null;
            }
        }

        static void EndPanel(Panel __state)
        {
            if (__state == null)
                return;
            __state.Collect = false;
            __state.BuildMs = __state.Clock.Elapsed.TotalMilliseconds;
            // Profiling stock construction should also count the actual grid children.
            __state.Buttons = __state.Grid.transform.childCount;
            __state.Layout();
            if (!__state.Streaming || __state.Rows.Count == 0)
                __state.Report("built");
        }

        sealed class Build
        {
            public Panel Panel;
            public Item Item;
            public Texture2D Previous;
            public bool Restored;

            public void Finish()
            {
                if (Restored)
                    return;
                Item.m_texIcon = Previous;
                Restored = true;
                building = null;
            }
        }

        // ShortMenuLoader's ctor prefix sees a non-white icon, so it does not load
        // the texture here. Restore the exact field even if another hook throws.
        static void BeforeButton(GameObject __0, Item __1, out Build __state)
        {
            __state = null;
            Panel p =
                menu != null && menu.Grid == __0
                    ? menu
                    : (colors != null && colors.Grid == __0 ? colors : null);
            if (p == null || !p.Collect || building != null || __1 == null)
                return;
            if (blank == null)
            {
                blank = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                blank.SetPixels(new Color[4]);
                blank.Apply();
                placeholder = Sprite.Create(blank, new Rect(0, 0, 2, 2), Vector2.zero);
            }
            building = __state = new Build
            {
                Panel = p,
                Item = __1,
                Previous = __1.m_texIcon,
            };
            __1.m_texIcon = blank;
        }

        static void Restore(Build __state)
        {
            if (__state != null)
                __state.Finish();
        }

        static void AfterButton(
            Build __state,
            GameObject ___goItem,
            UIButton ___gcBtn,
            ButtonEdit ___gcBtnEdit,
            UIEventTrigger ___gcEvent
        )
        {
            if (__state == null)
                return;
            __state.Finish();
            var slot = new Slot
            {
                Parent = __state.Panel,
                Go = ___goItem,
                Transform = ___goItem.transform,
                Btn = ___gcBtn,
                Edit = ___gcBtnEdit,
                Event = ___gcEvent,
                Item = __state.Item,
            };
            slot.Clicks = slot.Btn.onClick.Count;
            slot.Over = slot.Event.onHoverOver.Count;
            slot.Out = slot.Event.onHoverOut.Count;
            slots[slot.Go] = slot;
            slot.Parent.Rows.Add(slot);
        }

        static IEnumerable<CodeInstruction> ButtonIL(IEnumerable<CodeInstruction> instructions)
        {
            int changes = 0;
            foreach (var c in instructions)
            {
                var method = c.operand as MethodInfo;
                if (
                    method != null
                    && method.Name == "AddChild"
                    && method.DeclaringType == typeof(NGUITools)
                    && method.GetParameters().Length == 2
                )
                {
                    c.operand = typeof(Tabs).GetMethod("Rent", All);
                    changes++;
                }
                if (
                    method != null
                    && method.Name == "Create"
                    && method.DeclaringType == typeof(Sprite)
                    && method.GetParameters().Length == 3
                )
                {
                    c.operand = typeof(Tabs).GetMethod("SpriteFor", All);
                    changes++;
                }
                yield return c;
            }
            if (changes != 2)
                throw new InvalidOperationException("Unexpected SceneEdit button constructor");
        }

        static Sprite SpriteFor(Texture2D texture, Rect rect, Vector2 pivot)
        {
            return building != null && texture == blank
                ? placeholder
                : Sprite.Create(texture, rect, pivot);
        }

        static GameObject Rent(GameObject parent, GameObject prefab)
        {
            Panel p = building == null ? null : building.Panel;
            if (p != null && p.Grid == parent)
            {
                while (p.Pool.Count > 0)
                {
                    var go = p.Pool.Pop();
                    if (!go)
                        continue;
                    var t = go.transform;
                    t.SetParent(parent.transform, false);
                    t.localPosition = Vector3.zero;
                    t.localRotation = Quaternion.identity;
                    t.localScale = Vector3.one;
                    go.SetActive(true);
                    p.Reused++;
                    return go;
                }
            }
            return NGUITools.AddChild(parent, prefab);
        }

        static bool Clear(GameObject ___goItem)
        {
            Slot s;
            if (!___goItem || !slots.TryGetValue(___goItem, out s))
                return true;
            slots.Remove(___goItem);
            s.Removed = true;
            s.Release();
            if (
                !owner
                || poolLimit == 0
                || s.Parent.Pool.Count >= poolLimit
                || !s.Btn
                || !s.Edit
                || !s.Event
            )
                return true;
            // Preserve prefab delegates. Only pool buttons with the three expected
            // game callbacks, not buttons modified by other event handlers.
            if (
                s.Btn.onClick.Count != s.Clicks + 1
                || s.Event.onHoverOver.Count != s.Over + 1
                || s.Event.onHoverOut.Count != s.Out + 1
            )
                return true;
            if (!stash)
            {
                stash = new GameObject("EditAccelerator-Pool");
                stash.SetActive(false);
                stash.transform.SetParent(owner.transform, false);
            }
            s.Go.SetActive(false);
            s.Btn.onClick.RemoveAt(s.Clicks);
            s.Event.onHoverOver.RemoveAt(s.Over);
            s.Event.onHoverOut.RemoveAt(s.Out);
            s.Edit.m_MenuItem = null;
            s.Transform.SetParent(stash.transform, false);
            s.Parent.Pool.Push(s.Go);
            return false;
        }

        sealed class Image
        {
            public Sprite Sprite;
            public Texture2D Texture;
            public int Users;
            public LinkedListNode<Image> Idle;
            public Item VanillaItem;
        }

        sealed class Slot
        {
            public Panel Parent;
            public GameObject Go;
            public Transform Transform;
            public UIButton Btn;
            public ButtonEdit Edit;
            public UIEventTrigger Event;
            public Item Item;
            public int Clicks,
                Over,
                Out;
            public float Y;
            public bool Removed,
                Failed;
            public Image Image;

            public void Release()
            {
                if (Image == null)
                    return;
                if (Btn)
                    Btn.normalSprite2D = placeholder;
                if (--Image.Users == 0)
                    Image.Idle = unused.AddLast(Image);
                Image = null;
            }

            public void Load()
            {
                if (!Btn || !Edit || Edit.m_MenuItem != Item || Removed)
                {
                    Failed = true;
                    return;
                }
                Item item = Item;
                bind(ref item);
                Image img;
                // Vanilla m_texIconRef can allocate a new texture on every getter.
                // Never assign these back to SMenuItem: Dispose destroys m_texIcon.
                if (
                    item.m_texIcon
                    || !vanilla.TryGetValue(item, out img)
                    || !img.Texture
                    || !img.Sprite
                )
                {
                    Texture2D texture = item.m_texIconRef;
                    if (!texture)
                    {
                        Failed = true;
                        return;
                    }
                    if (!images.TryGetValue(texture, out img))
                    {
                        img = new Image
                        {
                            Texture = texture,
                            Sprite = Sprite.Create(
                                texture,
                                new Rect(0, 0, texture.width, texture.height),
                                Vector2.zero
                            ),
                        };
                        images.Add(texture, img);
                        if (!item.m_texIcon)
                        {
                            img.VanillaItem = item;
                            vanilla[item] = img;
                        }
                    }
                }
                if (img.Idle != null)
                {
                    unused.Remove(img.Idle);
                    img.Idle = null;
                }
                img.Users++;
                Image = img;
                Btn.normalSprite2D = img.Sprite;
            }
        }

        sealed class Panel
        {
            public GameObject Grid;
            public bool Collect,
                Streaming,
                Color;
            public List<Slot> Rows = new List<Slot>();
            public Stack<GameObject> Pool = new Stack<GameObject>();
            public Stopwatch Clock = new Stopwatch();
            public double BuildMs;
            public int Reused,
                Buttons;
            readonly UIGrid grid;
            readonly UIPanel view;
            readonly List<Slot> ordered = new List<Slot>();
            readonly List<Slot> bound = new List<Slot>();
            bool dirty,
                reported,
                filled,
                warmed;
            int source,
                shown;
            string category;
            float lastY,
                lastRange,
                idle;
            double iconMs;

            public Panel(GameObject go, bool color)
            {
                Grid = go;
                Color = color;
                grid = go.GetComponent<UIGrid>();
                // UIPanelSet starts inactive. GetComponentInParent may skip its Scroll View.
                view = go.transform.parent.GetComponent<UIPanel>();
                if (!grid || !view)
                    throw new InvalidOperationException("Missing NGUI grid or viewport");
                grid.onReposition += Layout;
            }

            public void Close()
            {
                if (grid)
                    grid.onReposition -= Layout;
            }

            public void Layout()
            {
                dirty = true;
            }

            public void Start(int count, string name)
            {
                Clock.Reset();
                Clock.Start();
                source = count;
                category = name;
                Rows.Clear();
                ordered.Clear();
                bound.Clear();
                dirty = true;
                reported = false;
                Reused = shown = 0;
                iconMs = 0;
                lastY = float.NaN;
                Streaming = Collect = stream && count >= threshold;
            }

            public void Report(string stage)
            {
                if (reported || !profile || source < threshold)
                    return;
                reported = true;
                try
                {
                    string path = Path.Combine(Paths.BepInExRootPath, "EditTabs.csv");
                    using (var w = new StreamWriter(path, true))
                    {
                        if (w.BaseStream.Length == 0)
                            w.WriteLine(
                                "utc,grid,category,stream,source,buttons,reused,build_ms,stage,elapsed_ms,icons,icon_ms"
                            );
                        w.WriteLine(
                            string.Format(
                                System.Globalization.CultureInfo.InvariantCulture,
                                "{0:s},{1},{2},{3},{4},{5},{6},{7:F2},{8},{9:F2},{10},{11:F2}",
                                DateTime.UtcNow,
                                Color ? "color" : "item",
                                category,
                                Streaming,
                                source,
                                Buttons,
                                Reused,
                                BuildMs,
                                stage,
                                Clock.Elapsed.TotalMilliseconds,
                                shown,
                                iconMs
                            )
                        );
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            public void Draw(bool prefetch, Stopwatch frame, ref int left)
            {
                if (
                    !Streaming
                    || Collect
                    || !Grid
                    || !Grid.activeInHierarchy
                    || !view
                    || Rows.Count == 0
                )
                    return;
                if (dirty)
                {
                    ordered.Clear();
                    foreach (var s in Rows)
                        if (!s.Removed && s.Go && s.Go.activeInHierarchy)
                        {
                            s.Y = s.Transform.localPosition.y;
                            ordered.Add(s);
                        }
                    ordered.Sort((a, b) => a.Y.CompareTo(b.Y));
                    dirty = false;
                    lastY = float.NaN;
                }
                if (ordered.Count == 0 || view.alpha <= 0f)
                    return;
                Vector4 region = view.finalClipRegion;
                float center = Grid
                    .transform.InverseTransformPoint(
                        view.transform.TransformPoint(new Vector3(region.x, region.y, 0))
                    )
                    .y;
                float row = Mathf.Max(1, grid.cellHeight);
                float range = Mathf.Max(row, region.w * 0.5f) + row;
                if (center != lastY || range != lastRange)
                {
                    lastY = center;
                    lastRange = range;
                    idle = Time.realtimeSinceStartup;
                    filled = warmed = false;
                }
                if (prefetch)
                {
                    if (!filled || warmed || Time.realtimeSinceStartup - idle < 0.15f)
                        return;
                    range += 2 * row;
                }
                else if (filled)
                    return;
                if (!prefetch)
                {
                    for (int i = bound.Count - 1; i >= 0; i--)
                    {
                        Slot s = bound[i];
                        if (
                            s.Removed
                            || !s.Go
                            || !s.Go.activeInHierarchy
                            || Mathf.Abs(s.Y - center) > range + 4 * row
                        )
                        {
                            s.Release();
                            bound.RemoveAt(i);
                        }
                    }
                }
                int first = 0,
                    end = ordered.Count;
                while (first < end)
                {
                    int mid = (first + end) / 2;
                    if (ordered[mid].Y <= center + range)
                        first = mid + 1;
                    else
                        end = mid;
                }
                // Fill top-to-bottom. Do not schedule stale rows after a scroll jump.
                for (int i = first - 1; i >= 0 && ordered[i].Y >= center - range; i--)
                {
                    Slot s = ordered[i];
                    if (s.Image != null || s.Removed || s.Failed)
                        continue;
                    double start = frame.Elapsed.TotalMilliseconds;
                    if (left <= 0 || (start >= milliseconds && left != perFrame))
                        return;
                    try
                    {
                        s.Load();
                        if (s.Image != null)
                        {
                            bound.Add(s);
                            shown++;
                        }
                    }
                    catch (Exception ex)
                    {
                        s.Failed = true;
                        if (!reported)
                            log.LogWarning("Icon: " + ex.Message);
                    }
                    left--;
                    iconMs += frame.Elapsed.TotalMilliseconds - start;
                    if (prefetch)
                        return;
                }
                if (prefetch)
                    warmed = true;
                else
                {
                    filled = true;
                    if (shown > 0)
                        Report("viewport");
                }
            }
        }

        static readonly Stopwatch budget = new Stopwatch();

        public static void Tick()
        {
            if (ReferenceEquals(owner, null))
                return;
            if (!owner)
            {
                Reset();
                return;
            }
            if (
                (menu == null || !menu.Streaming)
                && (colors == null || !colors.Streaming)
                && unused.Count <= CachedSprites
            )
                return;
            int left = perFrame;
            budget.Reset();
            budget.Start();
            if (menu != null)
                menu.Draw(false, budget, ref left);
            if (colors != null)
                colors.Draw(false, budget, ref left);
            if (menu != null)
                menu.Draw(true, budget, ref left);
            if (colors != null)
                colors.Draw(true, budget, ref left);
            while (unused.Count > CachedSprites)
            {
                Image img = unused.First.Value;
                unused.RemoveFirst();
                img.Idle = null;
                images.Remove(img.Texture);
                Image current;
                if (
                    img.VanillaItem != null
                    && vanilla.TryGetValue(img.VanillaItem, out current)
                    && current == img
                )
                    vanilla.Remove(img.VanillaItem);
                Obj.Destroy(img.Sprite);
            }
        }

        static void Reset()
        {
            if (menu != null)
                menu.Close();
            if (colors != null)
                colors.Close();
            foreach (var img in images.Values)
                if (img.Sprite)
                    Obj.Destroy(img.Sprite);
            images.Clear();
            vanilla.Clear();
            unused.Clear();
            slots.Clear();
            menu = colors = null;
            owner = null;
            if (stash)
                Obj.Destroy(stash);
            if (placeholder)
                Obj.Destroy(placeholder);
            if (blank)
                Obj.Destroy(blank);
            stash = null;
            placeholder = null;
            blank = null;
        }
    }
}
