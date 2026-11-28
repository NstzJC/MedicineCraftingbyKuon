namespace MedicineCraftingbyKuon
{
    // The game owns these registered entries. Read their current values without registering or saving them.
    internal readonly struct VanillaMotionSettings
    {
        private const string ModId = "sfi.vanillamachineanimations";
        internal readonly bool Active, LowFrameRate;
        private readonly bool useCycles, ignoreModules, checkPower;

        private VanillaMotionSettings(ModConfig config)
        {
            Active = true;
            // The external native_sprite rule falls back to contents for machines with no vanilla sprite state.
            useCycles = (config.Get("automatic_playback") as ConfigEntry<string>)?.Value == "vanilla";
            ignoreModules = (config.Get("ignore_module_only") as ConfigEntry<bool>)?.Value ?? true;
            checkPower = (config.Get("check_power") as ConfigEntry<bool>)?.Value ?? true;
            LowFrameRate = (config.Get("low_frame_rate") as ConfigEntry<bool>)?.Value ?? false;
        }

        internal static VanillaMotionSettings Read()
        {
            var mod = ModLoader.Mods.Find(m => m.IsEnabled && m.Manifest?.ID == ModId);
            var config = mod == null ? null : ModConfig.Find(ModId);
            return config == null ? default : new VanillaMotionSettings(config);
        }

        internal string ModeFor(GameItem machine)
        {
            if (!Active) return MachineMotion.Always;

            bool centrifuge = machine.identifier == Centrifuge.Id;
            if (centrifuge && checkPower)
            {
                int efficiency = machine.GetTagReadonly(ModuleHelper.TOTAL_PERCENTAGE_POWER_BONUS_INT).GetInt();
                var battery = MachineHelper.GetBatterySlot(machine)?.childItem;
                if (!PowerHelper.CanDrawPowerSource(battery, new Centrifuge.Ratings(0, 0, efficiency).Cost))
                    return MachineMotion.Still;
            }

            var input = MachineHelper.GetBodyStorage(machine, 2);
            bool hasWork = centrifuge ? (input as GameSlotInventory)?.childItem != null
                                      : (input as GameGridInventory)?.childItems.Count > 0;
            bool modulesOnly = !hasWork && centrifuge && MachineHelper.GetModuleInv(machine)?.childItems.Count > 0;
            if (useCycles)
                return machine.IsTag("BROKEN_MACHINE_TAG") || (ignoreModules && modulesOnly)
                    ? MachineMotion.Still : MachineMotion.OnUse;
            return hasWork || (modulesOnly && !ignoreModules) ? MachineMotion.Always : MachineMotion.Still;
        }
    }
}
