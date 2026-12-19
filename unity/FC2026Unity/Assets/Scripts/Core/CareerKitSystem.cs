using System;
using FC2026.World;
using UnityEngine;

namespace FC2026.Core
{
    /// <summary>
    /// Local kit preferences for the managed club. Stores per-save-slot presets
    /// inside CareerSaveData (v8) while keeping legacy PlayerPrefs compatibility.
    /// </summary>
    public static class CareerKitSystem
    {
        private static readonly Color[] Primary =
        {
            Color.clear,
            new Color32(0x11, 0xA9, 0xD8, 0xFF),
            new Color32(0x17, 0x35, 0x71, 0xFF),
            new Color32(0x72, 0x38, 0xB8, 0xFF),
            new Color32(0x13, 0x8B, 0x69, 0xFF),
            new Color32(0xEE, 0x70, 0x25, 0xFF)
        };

        private static readonly Color[] Secondary =
        {
            Color.clear,
            new Color32(0x08, 0x2E, 0x53, 0xFF),
            new Color32(0xF4, 0xF7, 0xFC, 0xFF),
            new Color32(0xF5, 0xD5, 0xFF, 0xFF),
            new Color32(0xE8, 0xF7, 0xF0, 0xFF),
            new Color32(0x16, 0x25, 0x39, 0xFF)
        };

        public static readonly string[] PresetNames =
        {
            "CLUB COLORS", "CYAN NIGHT", "AWAY WHITE", "VIOLET", "EMERALD", "SUNSET"
        };

        public static readonly string[] SlotNames = { "HOME", "AWAY", "THIRD", "GOALKEEPER" };

        public static void Normalize(CareerSaveData save)
        {
            if (save == null)
                return;

            save.kitConfig ??= new CareerKitConfig();
            if (save.kitConfig.slotPresets == null || save.kitConfig.slotPresets.Length != SlotNames.Length)
            {
                var resized = new int[SlotNames.Length];
                if (save.kitConfig.slotPresets != null)
                {
                    var count = Math.Min(save.kitConfig.slotPresets.Length, resized.Length);
                    Array.Copy(save.kitConfig.slotPresets, resized, count);
                }
                save.kitConfig.slotPresets = resized;
            }

            save.kitConfig.activeSlot = Clamp(save.kitConfig.activeSlot, 0, 2);
            for (var i = 0; i < save.kitConfig.slotPresets.Length; i++)
                save.kitConfig.slotPresets[i] = Clamp(save.kitConfig.slotPresets[i], 0, PresetNames.Length - 1);
        }

        public static void MigrateFromPlayerPrefs(CareerSaveData save, string clubId)
        {
            if (save == null || string.IsNullOrEmpty(clubId))
                return;

            Normalize(save);
            for (var slot = 0; slot < SlotNames.Length; slot++)
            {
                var key = Key(clubId, slot);
                if (PlayerPrefs.HasKey(key))
                    save.kitConfig.slotPresets[slot] = Clamp(PlayerPrefs.GetInt(key, 0), 0, PresetNames.Length - 1);
            }

            var activeKey = $"FC2026.Kit.Active.{clubId}";
            if (PlayerPrefs.HasKey(activeKey))
                save.kitConfig.activeSlot = Clamp(PlayerPrefs.GetInt(activeKey, 0), 0, 2);
        }

        public static int GetPreset(CareerSaveData save, string clubId, int slot)
        {
            if (slot < 0 || slot >= SlotNames.Length)
                return 0;
            if (save?.kitConfig?.slotPresets != null && slot < save.kitConfig.slotPresets.Length)
                return Clamp(save.kitConfig.slotPresets[slot], 0, PresetNames.Length - 1);
            return GetPreset(clubId, slot);
        }

        public static int GetActiveMatchSlot(CareerSaveData save, string clubId)
        {
            if (save?.kitConfig != null)
                return Clamp(save.kitConfig.activeSlot, 0, 2);
            return GetActiveMatchSlot(clubId);
        }

        public static void SetActiveMatchSlot(CareerSaveData save, string clubId, int slot)
        {
            var clamped = Clamp(slot, 0, 2);
            if (save != null)
            {
                Normalize(save);
                save.kitConfig.activeSlot = clamped;
            }
            SetActiveMatchSlot(clubId, clamped);
        }

        public static void SetPreset(CareerSaveData save, string clubId, int slot, int preset)
        {
            if (slot < 0 || slot >= SlotNames.Length)
                return;
            var clamped = Clamp(preset, 0, PresetNames.Length - 1);
            if (save != null)
            {
                Normalize(save);
                save.kitConfig.slotPresets[slot] = clamped;
            }
            SetPreset(clubId, slot, clamped);
        }

        public static Color GetPrimary(CareerSaveData save, string clubId, int slot, Color fallback)
        {
            var preset = GetPreset(save, clubId, slot);
            return preset == 0 ? fallback : Primary[preset];
        }

        public static Color GetSecondary(CareerSaveData save, string clubId, int slot, Color fallback)
        {
            var preset = GetPreset(save, clubId, slot);
            return preset == 0 ? fallback : Secondary[preset];
        }

        public static int GetPreset(string clubId, int slot)
        {
            if (string.IsNullOrEmpty(clubId))
                return 0;
            return Mathf.Clamp(PlayerPrefs.GetInt(Key(clubId, slot), 0), 0, PresetNames.Length - 1);
        }

        public static int GetActiveMatchSlot(string clubId)
        {
            if (string.IsNullOrEmpty(clubId))
                return 0;
            return Mathf.Clamp(PlayerPrefs.GetInt($"FC2026.Kit.Active.{clubId}", 0), 0, 2);
        }

        public static void SetActiveMatchSlot(string clubId, int slot)
        {
            if (string.IsNullOrEmpty(clubId))
                return;
            PlayerPrefs.SetInt($"FC2026.Kit.Active.{clubId}", Mathf.Clamp(slot, 0, 2));
            PlayerPrefs.Save();
        }

        public static void SetPreset(string clubId, int slot, int preset)
        {
            if (string.IsNullOrEmpty(clubId))
                return;
            PlayerPrefs.SetInt(Key(clubId, slot), Mathf.Clamp(preset, 0, PresetNames.Length - 1));
            PlayerPrefs.Save();
        }

        public static Color GetPrimary(string clubId, int slot, Color fallback)
        {
            var preset = GetPreset(clubId, slot);
            return preset == 0 ? fallback : Primary[preset];
        }

        public static Color GetSecondary(string clubId, int slot, Color fallback)
        {
            var preset = GetPreset(clubId, slot);
            return preset == 0 ? fallback : Secondary[preset];
        }

        public static Color PreviewPrimary(int preset, Color fallback)
        {
            preset = Mathf.Clamp(preset, 0, PresetNames.Length - 1);
            return preset == 0 ? fallback : Primary[preset];
        }

        public static Color PreviewSecondary(int preset, Color fallback)
        {
            preset = Mathf.Clamp(preset, 0, PresetNames.Length - 1);
            return preset == 0 ? fallback : Secondary[preset];
        }

        private static string Key(string clubId, int slot) => $"FC2026.Kit.{clubId}.{slot}";

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    }
}
