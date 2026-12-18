using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MedicineCraftingbyKuon
{
    [HarmonyPatch(typeof(ModConfigWindow), nameof(ModConfigWindow.Open))]
    internal static class MachineMotionConfigWindow
    {
        private static void Postfix(CustomUIWindow __result)
        {
            if (Entry.Enabled && __result?.id == "mod_config:" + Entry.Id)
            {
                MachineMotion.LocalizeConfig(__result);
                MachineModuleSettings.LocalizeWindow(__result);
                MedicinePuritySettings.LocalizeWindow(__result);
                CertificationSettings.LocalizeWindow(__result);
                ReactionYieldMenu.LocalizeWindow(__result);
            }
        }
    }

    internal enum PlaybackMode { Always, OnUse, Static, FollowVanilla }

    internal static partial class MachineMotion
    {
        internal const int Columns = 8;
        internal const int RotorFrames = 56, CertifierFrames = 48;
        private const double PlaybackSpeed = 0.75 * 0.75;
        internal const double RotorFrameMs = 35 / PlaybackSpeed, CertifierFrameMs = 40 / PlaybackSpeed;
        // The game stores the choice string and applies a dropdown by its index.
        private static readonly string[] ModeChoices = BuildChoices();
        private static string[] BuildChoices()
        {
            var choices = new List<string> { "always", "on_use", "static", "follow_vanilla" };
            AppendLegacyChoices(choices);
            return choices.ToArray();
        }
        static partial void AppendLegacyChoices(List<string> choices);
        static partial void ReadLegacyMode(string raw, ref int index);
        private static ConfigEntry<string> setting;
        private static PlaybackMode requestedMode;
        private static PlaybackMode? lastSetting;
        private static double nextRuleCheck, nextFrameUpdate;
        private static VanillaMotionSettings followed;

        private static int ModeIndex(string raw)
        {
            int index = Array.IndexOf(ModeChoices, raw, 0, 4);
            if (index < 0) ReadLegacyMode(raw, ref index);
            return Math.Max(0, index);
        }

        private sealed class Clip
        {
            internal Sprite Idle;
            internal Sprite[] Frames;
            internal double FrameMs;
            internal double Seconds => Frames.Length * FrameMs / 1000.0;
        }
        private sealed class View
        {
            internal string Key;
            internal PlaybackMode Mode;
            internal PlaybackMode? Requested;
            internal Clip Clip;
            internal double Start, RetryAfter;
            internal int Cycles;
            internal double LastOperation = double.NegativeInfinity;
            internal Sprite Last;
        }
        private static readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        private static readonly Dictionary<GameItemElement, View> views = new Dictionary<GameItemElement, View>();
        private static readonly List<GameItemElement> removed = new List<GameItemElement>();

        internal static bool NeedsUpdate { get; private set; }

        internal static void ConfigApplied(string modId)
        {
            if (modId != Entry.Id && modId != VanillaMotionSettings.ModId) return;
            nextRuleCheck = 0;
            NeedsUpdate = views.Count != 0;
        }

        internal static void WatchConfig()
        {
            if (setting == null) return;
            requestedMode = (PlaybackMode)ModeIndex(setting.Value);
            setting.OnChanged += ModeChanged;
        }

        private static void ModeChanged(string raw)
        {
            requestedMode = (PlaybackMode)ModeIndex(raw);
            ConfigApplied(Entry.Id);
        }

        internal static void MachineChanged(GameItem item)
        {
            if (!NeedsUpdate && lastSetting == PlaybackMode.FollowVanilla && item is GameItemElement machine &&
                views.TryGetValue(machine, out var view) && view.Mode != followed.ModeFor(machine))
            {
                nextRuleCheck = 0;
                NeedsUpdate = true;
            }
        }

        internal static void Forget(GameItemElement item) => views.Remove(item);

        internal static void Configure()
        {
            if (setting != null) return;
            setting = ModHelper.GetConfig(Entry.Id).Define("machine_animation_mode", ModeChoices[0], "Machine Animation / 机器动画",
                () => L.T("motion_cfg_label", "播放方式"),
                ModeChoices,
                () => L.T("motion_cfg_tip", "跟随模式读取「原版机器运行动画」的全局播放规则、模组判定、电量检查和低帧率设置。未启用该模组时，两台机器常态播放。"));
        }

        internal static void LocalizeConfig(CustomUIWindow window)
        {
            if (setting == null) return;
            window.SetTitle(Entry.DisplayName);
            window.Get("section_" + setting.Section)?.SetText(L.T("motion_cfg_cat", "机器动画"));
            var dropdown = window.Get(setting.Key);
            if (dropdown == null) return;
            var labels = new[] {
                L.T("motion_mode_always", "常态播放"), L.T("motion_mode_on_use", "操作时播放"),
                L.T("motion_mode_static", "静态贴图"), L.T("motion_mode_follow", "跟随原版动画")
            };
            dropdown.SetOptions(labels).SetIndex(ModeIndex(setting.Value), false);
        }

        internal static string KeyFor(string id)
        {
            if (id == MedicineCatalog.Centrifuge) return Centrifuge.ArtKey;
            return id == MedicineCatalog.Certifier ? CertificateMachine.SpriteKey : null;
        }

        internal static void Track(GameItem item)
        {
            string key = KeyFor(item?.identifier);
            if (key == null || !(item is GameItemElement view) || views.ContainsKey(view) ||
                view.state == null || view.IsDestroyed() || GeneralHelper.IsDisplayOnly(view)) return;
            views.Add(view, new View { Key = key });
            NeedsUpdate = true;
        }

        private static void SetMode(GameItemElement item, View view, PlaybackMode requested, PlaybackMode mode, double now)
        {
            if (view.Requested == requested && view.Mode == mode) return;
            if (requested != PlaybackMode.FollowVanilla) view.LastOperation = double.NegativeInfinity;
            view.Requested = requested;
            if (view.Last != null) item.ApplyAnimationFrame(view.Clip.Idle);
            view.Last = null;
            view.Cycles = 0;
            view.Start = now;
            view.Mode = mode;
        }

        internal static void Play(GameItem item)
        {
            if (!(item is GameItemElement machine) || !Entry.Enabled) return;
            Track(item);
            if (!views.TryGetValue(machine, out var view)) return;
            double now = Time.unscaledTimeAsDouble;
            var mode = requestedMode;
            if (mode == PlaybackMode.FollowVanilla)
            {
                NeedsUpdate = true;
                view.LastOperation = now;
                nextRuleCheck = 0;
                return;
            }
            if (mode != PlaybackMode.OnUse) return;
            SetMode(machine, view, mode, mode, now);
            if (view.Cycles == 0) view.Start = now;
            view.Cycles++;
            NeedsUpdate = true;
        }

        internal static Rect FrameRect(int frame, int width, int height, Rect sheet)
        {
            return new Rect(sheet.x + frame % Columns * width,
                            sheet.yMax - (1 + frame / Columns) * height, width, height);
        }

        private static Clip Load(string key)
        {
            if (clips.TryGetValue(key, out var existing)) return existing;
            var idle = ItemPresentation.Art(key);
            var sheet = ItemPresentation.Art(key + "_cycle");
            if (idle == null || sheet == null) return null;
            bool rotor = key == Centrifuge.ArtKey;
            int count = rotor ? RotorFrames : CertifierFrames;
            int width = rotor ? 64 : 48;
            const int height = 48;
            if (idle.rect.width != width || idle.rect.height != height ||
                sheet.rect.width != Columns * width || sheet.rect.height != ((count + Columns - 1) / Columns) * height)
                return null;
            var frames = new Sprite[count];
            try
            {
                var pivot = new Vector2(idle.pivot.x / width, idle.pivot.y / height);
                for (int i = 0; i < count; i++)
                    frames[i] = Sprite.Create(sheet.texture, FrameRect(i, width, height, sheet.rect), pivot,
                                              idle.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                return clips[key] = new Clip { Idle = idle, Frames = frames, FrameMs = rotor ? RotorFrameMs : CertifierFrameMs };
            }
            catch
            {
                foreach (var sprite in frames) if (sprite != null) UnityEngine.Object.Destroy(sprite);
                throw;
            }
        }

        internal static void Tick()
        {
            double now = Time.unscaledTimeAsDouble;
            var requested = requestedMode;
            bool following = requested == PlaybackMode.FollowVanilla;
            bool settingChanged = requested != lastSetting;
            bool refresh = settingChanged || now >= nextRuleCheck;
            if (refresh)
            {
                followed = following ? VanillaMotionSettings.Read() : default;
                nextRuleCheck = now + 0.15;
                lastSetting = requested;
            }
            if (followed.LowFrameRate)
            {
                if (!settingChanged && now + 0.000001 < nextFrameUpdate) return;
                nextFrameUpdate = Math.Max(now, nextFrameUpdate + 1.0 / 30.0);
            }
            else nextFrameUpdate = 0;
            NeedsUpdate = false;
            foreach (var pair in views)
            {
                var item = pair.Key;
                if (item.IsDestroyed()) { removed.Add(item); continue; }
                try
                {
                    var view = pair.Value;
                    if (refresh || view.Requested != requested)
                        SetMode(item, view, requested, following ? followed.ModeFor(item) : requested, now);
                    var mode = view.Mode;
                    bool singleOperation = following && mode == PlaybackMode.OnUse;
                    if (mode == PlaybackMode.Static || (mode == PlaybackMode.OnUse && (singleOperation
                        ? double.IsNegativeInfinity(view.LastOperation) : view.Cycles == 0))) continue;
                    if (view.Clip == null)
                    {
                        NeedsUpdate = true;
                        if (now < view.RetryAfter) continue;
                        view.RetryAfter = now + 1;
                        view.Clip = Load(view.Key);
                        if (view.Clip == null) continue;
                    }
                    double elapsed = Math.Max(0, now - (singleOperation ? view.LastOperation : view.Start));
                    var clip = view.Clip;
                    if (mode == PlaybackMode.OnUse && elapsed >= (singleOperation ? 1 : view.Cycles) * clip.Seconds)
                    {
                        item.ApplyAnimationFrame(clip.Idle);
                        view.Cycles = 0;
                        if (singleOperation) view.LastOperation = double.NegativeInfinity;
                        view.Last = null;
                        continue;
                    }
                    NeedsUpdate = true;
                    int frame = (int)(elapsed * 1000 / clip.FrameMs % clip.Frames.Length);
                    if (followed.LowFrameRate) frame -= frame % 2;
                    Sprite sprite = clip.Frames[frame];
                    var image = item.background?.image;
                    var drag = item.fakeBackground?.image;
                    if (sprite != view.Last || (image != null && image.sprite != sprite) || (drag != null && drag.sprite != sprite))
                        item.ApplyAnimationFrame(sprite);
                    view.Last = sprite;
                }
                catch (Exception e)
                {
                    Entry.Warn("机器动画已停止。" + e.Message);
                    removed.Add(item);
                }
            }
            foreach (var item in removed) views.Remove(item);
            removed.Clear();
        }

        internal static void ResetViews()
        {
            foreach (var pair in views)
                if (!pair.Key.IsDestroyed() && pair.Value.Last != null) pair.Key.ApplyAnimationFrame(pair.Value.Clip.Idle);
            views.Clear();
            NeedsUpdate = false;
            removed.Clear();
            lastSetting = null;
            nextRuleCheck = nextFrameUpdate = 0;
        }

        internal static void Clear()
        {
            if (setting != null) setting.OnChanged -= ModeChanged;
            ResetViews();
            foreach (var clip in clips.Values)
                foreach (var sprite in clip.Frames) UnityEngine.Object.Destroy(sprite);
            clips.Clear();
            followed = default;
        }
    }
}
