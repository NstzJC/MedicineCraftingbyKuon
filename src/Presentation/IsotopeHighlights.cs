using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace MedicineCraftingbyKuon
{
    [Flags]
    internal enum HighlightKind
    {
        None = 0,
        Donor = 1,
        NeedsCert = 2,
        HasDonor = 4,
        HasNeedsCert = 8
    }

    internal static class IsotopeHighlights
    {
        internal static readonly Color DonorColor = new Color(0.30f, 0.90f, 0.35f, 0.95f);
        internal static readonly Color IncompleteColor = new Color(1.00f, 0.70f, 0.10f, 0.95f);
        internal static readonly Color DonorContainerColor = new Color(0.25f, 0.85f, 0.95f, 0.95f);
        internal static readonly Color IncompleteContainerColor = new Color(1.00f, 0.70f, 0.10f, 0.92f);

        private const float ItemThickness = 1.6f;
        private const float TabThickness = 1.4f;
        private const float CornerRadius = 2.4f;

        private static readonly ConditionalWeakTable<PixelWindow, CertificateMachine> machines = new ConditionalWeakTable<PixelWindow, CertificateMachine>();
        private static readonly Dictionary<object, GameObject> frames = new Dictionary<object, GameObject>();
        private static readonly Dictionary<GraphNodeStorage, HighlightKind> matches = new Dictionary<GraphNodeStorage, HighlightKind>();
        private static readonly HashSet<object> shown = new HashSet<object>();
        private static readonly List<object> expired = new List<object>();
        private static readonly FieldInfo tabList = AccessTools.Field(typeof(MachineryTabs), "tabs");
        private static CertificateMachine focused;
        private static int performance;
        private static int medicineYieldUL;
        private static double nextScan;

        internal static void Register(PixelWindow window, CertificateMachine host)
        {
            machines.Add(window, host);
            window.openCallback += Tick;
        }

        internal static void Invalidate()
        {
            nextScan = 0;
            Tick();
        }

        internal static void Tick()
        {
            if (!Entry.Enabled) return;
            // The native list covers direct Hide(), restored windows and refocusing an
            // already-open machine, which do not all emit a close/open callback.
            var windows = WindowsHandler.current?.visibleWindows;
            var front = FrontMachine(windows);
            int current = front?.ExtractionPerformance ?? int.MinValue;
            if (front == null || current == int.MinValue)
            {
                if (focused != null) Clear();
                return;
            }
            double now = Time.unscaledTimeAsDouble;
            int yieldUL = front.MedicineYieldUL;
            if (front == focused && current == performance && yieldUL == medicineYieldUL && now < nextScan) return;
            focused = front;
            performance = current;
            medicineYieldUL = yieldUL;
            nextScan = now + 0.25;
            matches.Clear();
            shown.Clear();
            var shop = EmporiumEntry.Instance;
            if (shop != null)
            {
                Scan(shop.invElement); Scan(shop.frontInvinvElement); Scan(shop.backInvinvElement);
                Scan(shop.backInvinvElementCounter); Scan(shop.showcaseElement); Scan(shop.bazarLeftinvElement);
                Scan(shop.hiddenElement); Scan(shop.docInvElement); Scan(shop.trashcanInvElement);
                Scan(shop.soldElement); Scan(shop.afterhourWindow);
            }
            foreach (var window in windows)
            {
                if (window == null) continue;
                Scan(window);
                MarkTabs(window.childElement);
            }
            foreach (var pair in matches)
                if (pair.Value != HighlightKind.None && pair.Key is GameItemElement view) ShowItem(view, pair.Value);
            expired.Clear();
            foreach (var key in frames.Keys)
                if (!shown.Contains(key)) expired.Add(key);
            foreach (var key in expired) Remove(key);
            expired.Clear();
        }

        // The native storage graph exposes every page of a MachineryTabs, even when its
        // window is closed. Cache the subtree result so hits propagate to each container.
        private static HighlightKind Scan(GraphNodeStorage node)
        {
            if (node == null) return HighlightKind.None;
            if (matches.TryGetValue(node, out var hit)) return hit;
            matches[node] = HighlightKind.None;
            if (node is GameItem item)
            {
                if (CertifierBatchAdapter.CanHighlight(item, performance, medicineYieldUL)) hit |= HighlightKind.Donor;
                if (CertifierBatchAdapter.NeedsCertificationHighlight(item)) hit |= HighlightKind.NeedsCert;
                var inner = Scan(item.contentWindow);
                if ((inner & (HighlightKind.Donor | HighlightKind.HasDonor)) != 0) hit |= HighlightKind.HasDonor;
                if ((inner & (HighlightKind.NeedsCert | HighlightKind.HasNeedsCert)) != 0) hit |= HighlightKind.HasNeedsCert;
            }
            else if (node is GameInventory inventory)
            {
                foreach (var child in inventory.childItems) hit |= Propagate(Scan(child));
            }
            else
            {
                foreach (var child in node.children) hit |= Propagate(Scan(child));
            }
            matches[node] = hit;
            return hit;
        }

        private static HighlightKind Propagate(HighlightKind child)
        {
            var result = HighlightKind.None;
            if ((child & (HighlightKind.Donor | HighlightKind.HasDonor)) != 0) result |= HighlightKind.HasDonor;
            if ((child & (HighlightKind.NeedsCert | HighlightKind.HasNeedsCert)) != 0) result |= HighlightKind.HasNeedsCert;
            return result;
        }

        private static HighlightKind PageMatches(MachineryTabs tabs, int index)
        {
            var inventory = tabs.GetTabInventory(index);
            if (inventory != null) return Scan(inventory);
            var hit = HighlightKind.None;
            foreach (var storage in MachineryContainerUtils.Collect(tabs.GetPage(index)))
                hit |= Scan(storage);
            return hit;
        }

        private static void MarkTabs(PixelElement element)
        {
            switch (element)
            {
                case MachineryPanelRow row:
                    foreach (var childPanel in row.Panels) MarkTabs(childPanel.content);
                    return;
                case MachineryStack stack:
                    foreach (var child in stack.elements) MarkTabs(child);
                    return;
                case MachineryPanel panel:
                    MarkTabs(panel.content);
                    return;
                case MachineryIntake intake:
                    MarkTabs(intake.content);
                    return;
            }
            if (!(element is MachineryTabs tabs) || !(tabList?.GetValue(tabs) is IList buttons)) return;
            for (int i = 0; i < tabs.count; i++)
            {
                var hit = PageMatches(tabs, i);
                if (hit == HighlightKind.None) continue;
                var anchor = ModReflect.Get<TreeNodeRender>(buttons[i], "plate")?.rectTransform;
                if (anchor != null)
                {
                    ContainerColors(hit, out var primary, out var secondary);
                    Show(anchor, anchor, primary, secondary, TabThickness, CornerRadius, null, false);
                }
            }
            if (tabs.selected >= 0 && tabs.selected < tabs.count) MarkTabs(tabs.GetPage(tabs.selected));
        }

        internal static CertificateMachine FrontMachine(List<PixelWindow> visible)
        {
            if (visible == null) return null;
            CertificateMachine front = null;
            long latest = long.MinValue;
            foreach (var window in visible)
                if (window != null && window.focusStamp >= latest && machines.TryGetValue(window, out var host))
                {
                    front = host;
                    latest = window.focusStamp;
                }
            return front;
        }

        internal static void RefreshItem(GameItemElement view)
        {
            if (focused == null || view == null) return;
            var hit = HighlightKind.None;
            if (CertifierBatchAdapter.CanHighlight(view, performance, medicineYieldUL)) hit |= HighlightKind.Donor;
            if (CertifierBatchAdapter.NeedsCertificationHighlight(view)) hit |= HighlightKind.NeedsCert;
            if (matches.TryGetValue(view, out var prior))
                hit |= prior & (HighlightKind.HasDonor | HighlightKind.HasNeedsCert);
            matches[view] = hit;
            if (hit == HighlightKind.None) Remove(view);
            else ShowItem(view, hit);
        }

        internal static void ResolveColors(HighlightKind kind, out Color primary, out Color secondary)
        {
            if ((kind & HighlightKind.Donor) != 0)
            {
                primary = secondary = DonorColor;
                return;
            }
            if ((kind & HighlightKind.NeedsCert) != 0)
            {
                primary = secondary = IncompleteColor;
                return;
            }
            ContainerColors(kind, out primary, out secondary);
        }

        private static void ContainerColors(HighlightKind kind, out Color primary, out Color secondary)
        {
            bool donor = (kind & (HighlightKind.Donor | HighlightKind.HasDonor)) != 0;
            bool incomplete = (kind & (HighlightKind.NeedsCert | HighlightKind.HasNeedsCert)) != 0;
            if (donor && incomplete)
            {
                primary = DonorContainerColor;
                secondary = IncompleteContainerColor;
            }
            else if (donor)
            {
                primary = secondary = DonorContainerColor;
            }
            else
            {
                primary = secondary = IncompleteContainerColor;
            }
        }

        private static void ShowItem(GameItemElement view, HighlightKind kind)
        {
            if (view.parentInventory == null || view.IsDestroyed()) return;
            if (focused != null && ReferenceEquals(view, focused.Machine)) { Remove(view); return; }
            bool donor = CertifierBatchAdapter.CanHighlight(view, performance, medicineYieldUL);
            bool incomplete = CertifierBatchAdapter.NeedsCertificationHighlight(view);
            var effective = (donor ? HighlightKind.Donor : HighlightKind.None) |
                (incomplete ? HighlightKind.NeedsCert : HighlightKind.None) |
                (view.contentWindow != null ? (kind & (HighlightKind.HasDonor | HighlightKind.HasNeedsCert)) : HighlightKind.None);
            if (effective == HighlightKind.None) { Remove(view); return; }
            var anchor = FrameAnchor(view);
            if (anchor == null || anchor.rect.width <= 0 || anchor.rect.height <= 0) anchor = view.rectTransform;
            if (anchor == null) return;
            ResolveColors(effective, out var primary, out var secondary);
            bool flipped = (view.shape?.flipped ?? false) || (view.modifiedShape?.flipped ?? false);
            var shape = view.shape ?? view.modifiedShape;
            Show(view, anchor, primary, secondary, ItemThickness, CornerRadius, shape, flipped);
        }

        private static RectTransform FrameAnchor(GameItemElement view)
        {
            bool rotated = (view.shape?.orientation ?? 0) != 0 || (view.modifiedShape?.orientation ?? 0) != 0;
            return rotated ? view.rotator?.rectTransform ?? view.rectTransform : view.rectTransform;
        }

        private static void Show(object key, RectTransform anchor, Color primary, Color secondary,
            float thickness, float radius, GridShape shape, bool flipped)
        {
            if (anchor == null || !anchor.gameObject.activeInHierarchy) return;
            shown.Add(key);
            IsotopeFrame border;
            GameObject node;
            if (frames.TryGetValue(key, out node))
            {
                if (node != null && node.transform.parent == anchor)
                {
                    border = node.GetComponent<IsotopeFrame>();
                    if (border != null)
                    {
                        ApplyMirror(node.transform, anchor, flipped);
                        border.Configure(primary, secondary, thickness, radius, shape);
                        return;
                    }
                }
                Remove(key);
            }
            node = new GameObject("MedicineCraftingbyKuon_IsotopeFrame", typeof(RectTransform));
            node.layer = anchor.gameObject.layer;
            var rect = (RectTransform)node.transform;
            rect.SetParent(anchor, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localRotation = Quaternion.identity;
            ApplyMirror(rect, anchor, flipped);
            border = node.AddComponent<IsotopeFrame>();
            border.raycastTarget = false;
            border.Configure(primary, secondary, thickness, radius, shape);
            frames.Add(key, node);
        }

        private static void ApplyMirror(Transform node, RectTransform anchor, bool flipped)
        {
            bool anchorMirrored = anchor != null && anchor.localScale.x < 0f;
            float sx = (flipped ^ anchorMirrored) ? -1f : 1f;
            if (Mathf.Abs(node.localScale.x - sx) > 0.001f || node.localScale.y != 1f || node.localScale.z != 1f)
                node.localScale = new Vector3(sx, 1f, 1f);
        }

        internal static void Remove(object key)
        {
            if (!frames.TryGetValue(key, out var frame)) return;
            frames.Remove(key);
            DisposeFrame(frame);
        }

        private static void DisposeFrame(GameObject frame)
        {
            if (frame == null) return;
            frame.SetActive(false);
            UnityEngine.Object.Destroy(frame);
        }

        private static void ClearFrames()
        {
            foreach (var frame in frames.Values) DisposeFrame(frame);
            frames.Clear();
        }

        internal static void Clear()
        {
            focused = null;
            matches.Clear();
            shown.Clear();
            expired.Clear();
            ClearFrames();
        }
    }

    internal sealed class IsotopeFrame : MaskableGraphic
    {
        private const float MaxFeather = 0.5f;
        private const int ArcSegments = 4;
        private static readonly float[] RowAlpha = { 0f, 1f, 1f, 0f };

        private Color primaryColor = Color.white;
        private Color secondaryColor = Color.white;
        private float thickness = 1.6f;
        private float cornerRadius = 2.4f;
        private GridShape shapeRef;
        private int gridW = 1, gridH = 1;
        private bool[] cells;

        internal void Configure(Color primary, Color secondary, float strokeThickness, float radius, GridShape shape)
        {
            bool changed = primaryColor != primary || secondaryColor != secondary ||
                Mathf.Abs(thickness - strokeThickness) > 0.001f ||
                Mathf.Abs(cornerRadius - radius) > 0.001f ||
                !ReferenceEquals(shapeRef, shape);
            if (!changed) return;
            primaryColor = primary;
            secondaryColor = secondary;
            color = primary;
            thickness = strokeThickness;
            cornerRadius = radius;
            shapeRef = shape;
            ExtractMask(shape, out gridW, out gridH, out cells);
            SetVerticesDirty();
        }

        private static void ExtractMask(GridShape shape, out int w, out int h, out bool[] mask)
        {
            w = 1;
            h = 1;
            mask = null;
            if (shape == null || shape.width <= 0 || shape.height <= 0 || shape.width > 64 || shape.height > 64) return;
            bool anyEmpty = false;
            bool anyFilled = false;
            int sw = shape.width, sh = shape.height;
            var grid = new bool[sw * sh];
            for (int y = 0; y < sh; y++)
            {
                for (int x = 0; x < sw; x++)
                {
                    bool filled = shape.GetLocal(x, y) != 0;
                    grid[y * sw + x] = filled;
                    if (filled) anyFilled = true; else anyEmpty = true;
                }
            }
            if (!anyFilled || !anyEmpty) return;
            w = sw;
            h = sh;
            mask = grid;
        }

        protected override void OnPopulateMesh(VertexHelper mesh) =>
            Draw(mesh, GetPixelAdjustedRect(), primaryColor, secondaryColor, thickness, cornerRadius, gridW, gridH, cells);

        internal static void Draw(VertexHelper mesh, Rect rect, Color32 color) =>
            Draw(mesh, rect, color, color, 1.6f, 2.4f, 1, 1, null);

        internal static void Draw(VertexHelper mesh, Rect rect, Color primary, Color secondary,
            float strokeThickness, float radius, int gw, int gh, bool[] mask)
        {
            mesh.Clear();
            if (rect.width <= 0f || rect.height <= 0f) return;
            if (mask == null || gw <= 0 || gh <= 0 || mask.Length != gw * gh)
            {
                gw = 1;
                gh = 1;
                mask = null;
            }
            float cw = rect.width / gw;
            float ch = rect.height / gh;
            float minCell = Mathf.Min(cw, ch);
            float t = Mathf.Clamp(strokeThickness, 0.5f, minCell * 0.45f);
            float f = Mathf.Min(MaxFeather, t * 0.5f);
            float ro = Mathf.Clamp(radius, Mathf.Min(t + f, minCell * 0.45f), minCell * 0.45f);
            float[] offsets = { -f, f, t - f, t + f };

            bool At(int x, int y) => x >= 0 && y >= 0 && x < gw && y < gh && (mask == null || mask[y * gw + x]);

            Color32 SampleColor(float px, float py, float alphaMul)
            {
                Color c;
                if (primary == secondary)
                {
                    c = primary;
                }
                else
                {
                    float u = Mathf.Clamp01(((px - rect.xMin) / rect.width + (rect.yMax - py) / rect.height) * 0.5f);
                    c = Color.Lerp(primary, secondary, u);
                }
                return new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a * alphaMul) * 255f));
            }

            void AddBand(float ax, float ay, float bx, float by, float nx, float ny)
            {
                if (Mathf.Abs(bx - ax) < 0.0001f && Mathf.Abs(by - ay) < 0.0001f) return;
                int start = mesh.currentVertCount;
                for (int r = 0; r < 4; r++)
                {
                    float o = offsets[r];
                    float a = RowAlpha[r];
                    float pax = ax + nx * o, pay = ay + ny * o;
                    float pbx = bx + nx * o, pby = by + ny * o;
                    mesh.AddVert(new Vector2(pax, pay), SampleColor(pax, pay, a), Vector2.zero);
                    mesh.AddVert(new Vector2(pbx, pby), SampleColor(pbx, pby, a), Vector2.zero);
                }
                for (int r = 0; r < 3; r++)
                {
                    int row0 = start + r * 2;
                    int row1 = row0 + 2;
                    mesh.AddTriangle(row0, row0 + 1, row1 + 1);
                    mesh.AddTriangle(row0, row1 + 1, row1);
                }
            }

            void AddConvexCorner(float vx, float vy, float ux, float uy, float wx, float wy)
            {
                float cx = vx + ux * ro + wx * ro;
                float cy = vy + uy * ro + wy * ro;
                int start = mesh.currentVertCount;
                for (int s = 0; s <= ArcSegments; s++)
                {
                    float angle = (Mathf.PI * 0.5f) * s / ArcSegments;
                    float ca = Mathf.Cos(angle);
                    float sa = Mathf.Sin(angle);
                    float dx = -ux * ca - wx * sa;
                    float dy = -uy * ca - wy * sa;
                    for (int r = 0; r < 4; r++)
                    {
                        float rad = Mathf.Max(0f, ro - offsets[r]);
                        float px = cx + dx * rad;
                        float py = cy + dy * rad;
                        mesh.AddVert(new Vector2(px, py), SampleColor(px, py, RowAlpha[r]), Vector2.zero);
                    }
                }
                for (int s = 0; s < ArcSegments; s++)
                {
                    int col0 = start + s * 4;
                    int col1 = col0 + 4;
                    for (int r = 0; r < 3; r++)
                    {
                        mesh.AddTriangle(col0 + r, col1 + r, col1 + r + 1);
                        mesh.AddTriangle(col0 + r, col1 + r + 1, col0 + r + 1);
                    }
                }
            }

            void AddReflexCorner(float vx, float vy, float ux, float uy, float wx, float wy)
            {
                int start = mesh.currentVertCount;
                for (int r = 0; r < 4; r++)
                {
                    float o = offsets[r];
                    float a = RowAlpha[r];
                    float p0x = vx + ux * o, p0y = vy + uy * o;
                    float p1x = vx + (ux + wx) * o, p1y = vy + (uy + wy) * o;
                    float p2x = vx + wx * o, p2y = vy + wy * o;
                    mesh.AddVert(new Vector2(p0x, p0y), SampleColor(p0x, p0y, a), Vector2.zero);
                    mesh.AddVert(new Vector2(p1x, p1y), SampleColor(p1x, p1y, a), Vector2.zero);
                    mesh.AddVert(new Vector2(p2x, p2y), SampleColor(p2x, p2y, a), Vector2.zero);
                }
                for (int r = 0; r < 3; r++)
                {
                    int row0 = start + r * 3;
                    int row1 = row0 + 3;
                    mesh.AddTriangle(row0, row0 + 1, row1 + 1);
                    mesh.AddTriangle(row0, row1 + 1, row1);
                    mesh.AddTriangle(row0 + 1, row0 + 2, row1 + 2);
                    mesh.AddTriangle(row0 + 1, row1 + 2, row1 + 1);
                }
            }

            for (int y = 0; y < gh; y++)
            {
                float y1 = rect.yMax - y * ch;
                float y0 = y1 - ch;
                for (int x = 0; x < gw; x++)
                {
                    if (!At(x, y)) continue;
                    float x0 = rect.xMin + x * cw;
                    float x1 = x0 + cw;
                    bool top = !At(x, y - 1);
                    bool bottom = !At(x, y + 1);
                    bool left = !At(x - 1, y);
                    bool right = !At(x + 1, y);

                    if (top)
                    {
                        float a = left ? x0 + ro : x0;
                        float b = right ? x1 - ro : x1;
                        AddBand(a, y1, b, y1, 0f, -1f);
                    }
                    if (bottom)
                    {
                        float a = left ? x0 + ro : x0;
                        float b = right ? x1 - ro : x1;
                        AddBand(b, y0, a, y0, 0f, 1f);
                    }
                    if (left)
                    {
                        float a = top ? y1 - ro : y1;
                        float b = bottom ? y0 + ro : y0;
                        AddBand(x0, b, x0, a, 1f, 0f);
                    }
                    if (right)
                    {
                        float a = top ? y1 - ro : y1;
                        float b = bottom ? y0 + ro : y0;
                        AddBand(x1, a, x1, b, -1f, 0f);
                    }

                    // Convex outer corners
                    if (top && left) AddConvexCorner(x0, y1, 1f, 0f, 0f, -1f);
                    if (top && right) AddConvexCorner(x1, y1, -1f, 0f, 0f, -1f);
                    if (bottom && left) AddConvexCorner(x0, y0, 1f, 0f, 0f, 1f);
                    if (bottom && right) AddConvexCorner(x1, y0, -1f, 0f, 0f, 1f);

                    // Reflex (concave) inner corners where two neighbor edges meet an empty diagonal
                    if (!top && !left && !At(x - 1, y - 1)) AddReflexCorner(x0, y1, 1f, 0f, 0f, -1f);
                    if (!top && !right && !At(x + 1, y - 1)) AddReflexCorner(x1, y1, -1f, 0f, 0f, -1f);
                    if (!bottom && !left && !At(x - 1, y + 1)) AddReflexCorner(x0, y0, 1f, 0f, 0f, 1f);
                    if (!bottom && !right && !At(x + 1, y + 1)) AddReflexCorner(x1, y0, -1f, 0f, 0f, 1f);
                }
            }
        }
    }
}
