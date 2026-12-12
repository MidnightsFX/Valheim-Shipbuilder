using BepInEx;
using BepInEx.Configuration;
using Shipbuilder.Common;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;

#pragma warning disable IDE0130
namespace Shipbuilder {
#pragma warning restore IDE0130
    internal class ValConfig {
        public static ConfigFile cfg;
        
        // Add Client sided config entries under here
        public static ConfigEntry<bool> EnableDebugMode;
        public static ConfigEntry<bool> EnableTerminalColors;
        public static ConfigEntry<float> ShipZoom;

        // Add Server synced config entries under here
        public static ConfigEntry<int> MaxPartsPerShip;
        public static ConfigEntry<int> MaxHoldSlots;
        public static ConfigEntry<float> WreckRefundShare;
        public static ConfigEntry<float> LengthPerMast;
        public static ConfigEntry<float> LengthPerTurret;
        public static ConfigEntry<float> TurretRange;
        public static ConfigEntry<bool> TurretsNeedAmmo;
        public static ConfigEntry<float> LengthPerLadder;
        public static ConfigEntry<float> OarSpeed;
        public static ConfigEntry<float> ConfigApplyDelay;
        public static ConfigEntry<float> ConfigPollIntervalSeconds;

        public static readonly string cfgFolder = Shipbuilder.PluginName;

        // How long a burst of setting changes has to go quiet before the config file is written.
        private const float SaveDelaySeconds = 1f;
        private static bool savePending = false;

        public ValConfig(ConfigFile cf) {
            // ensure all the config values are created
            cfg = cf;
            // Off for the whole session. Binding writes nothing; the plugin writes once when Awake finishes,
            // then EnableDeferredSave batches every later change.
            cfg.SaveOnConfigSet = false;
            CreateConfigValues(cf);
            Logger.SetDebugLogging(EnableDebugMode.Value);

            // Watch #1. Registering before ConfigFileWatcher.Initialize() only touches a dictionary, so
            // ordering against YamlConfigManager.Init() does not matter.
            ConfigFileWatcher.Register(cfg.ConfigFilePath, OnMainConfigFileChanged);
        }

        // A client must not reload: Jotunn has already replaced its in-memory values with the server's,
        // and a reload would clobber them with whatever this machine happens to have on disk.
        //
        // Not routed through ConfigChangeDebouncer -- Reload raises SettingChanged per entry, and those
        // are already debounced individually by whichever handler is attached to them.
        private static void OnMainConfigFileChanged(string _) {
            if (ZNet.instance == null || ZNet.instance.IsServer() == false) { return; }
            Logger.LogInfo("Configuration file has been changed, reloading settings.");
            cfg.Reload();
        }

        // Called once plugin setup has finished binding.
        //
        // With SaveOnConfigSet on, BepInEx rewrites the whole file synchronously for each value that changes.
        // A mod with many items has a config of several hundred KB, and a server config sync, or an admin
        // closing Configuration Manager after a few edits, changes dozens of entries in one frame. That was
        // dozens of full rewrites in that frame, on the server and on every client, which is enough to stall
        // past the network timeout. Changes now mark the file dirty and it is written once, after they settle.
        internal static void EnableDeferredSave() {
            cfg.SaveOnConfigSet = false;
            cfg.SettingChanged += (_, _) => {
                savePending = true;
                ConfigChangeDebouncer.Schedule(cfg, SavePending, SaveDelaySeconds);
            };
        }

        // Writes the file if anything changed since the last write. The plugin also calls this on shutdown,
        // since a write still waiting on its delay would otherwise be lost when the game closes.
        internal static void SavePending() {
            if (savePending == false) { return; }
            savePending = false;
            try {
                Save();
            } catch (IOException e) {
                // Most likely another program has the file open. Leave it pending for the next change or shutdown.
                savePending = true;
                Logger.LogWarning($"Could not write the config file, will retry: {e.Message}");
            }
        }

        // Writes the file and re-stamps the watcher, so our own write is not taken for an external edit and
        // reloaded on the next poll.
        internal static void Save() {
            cfg.Save();
            ConfigFileWatcher.RefreshStamp(cfg.ConfigFilePath);
        }

        private void CreateConfigValues(ConfigFile Config) {
            // Debugmode
            EnableDebugMode = Config.Bind("Client config", "EnableDebugMode", false,
                new ConfigDescription("Enables Debug logging.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true }));
            EnableDebugMode.SettingChanged += Logger.EnableDebugLogging;

            // Read by TerminalOutput. Only affects what the console shows; the BepInEx log is always
            // written as plain text.
            EnableTerminalColors = Config.Bind("Client config", "EnableTerminalColors", true,
                new ConfigDescription("Colours this mod's console command output by severity.",
                null,
                new ConfigurationManagerAttributes { }));

            ShipZoom = Config.Bind("Client config", "Ship Zoom", 3f,
                new ConfigDescription("How many times further than usual the camera may zoom out at the helm or in a seat of a full-sized ship. Smaller ships get a smaller share of it. 1 keeps the game's own distance.",
                new AcceptableValueRange<float>(1f, 6f),
                new ConfigurationManagerAttributes { }));

            // Instantiate server synced config entries here
            ConfigApplyDelay = BindServerConfig("Config", "Config Apply Delay", 1f, "Delay in seconds before a changed config entry is applied in-game. Coalesces a burst of rapid edits (typing, file reloads, server sync) into a single apply. Set to 0 to apply instantly.", true, 0f, 10f);

            // Read by Common/Config/ConfigFileWatcher every frame, so it is bound rather than hardcoded:
            // an admin editing yaml wants a short interval, a busy server wants a long one.
            ConfigPollIntervalSeconds = BindServerConfig("Config", "Config Poll Interval", 30f, "Seconds between checks for edits to this mod's yaml config files and its BepInEx config file. Lower reacts faster to a hand edit, higher does less disk work.", true, 1f, 300f);

            // Ship limits that are the same for every tier. Per-tier sizes, materials and stats are in ShipTiers.yaml.
            MaxPartsPerShip = BindServerConfig("Ships", "Max Parts Per Ship", 300, "Most pieces one ship may be built from. Every piece becomes part of the launched ship's model and collision, so very large counts cost frame rate for everyone near it.", false, 20, 1000);
            MaxHoldSlots = BindServerConfig("Ships", "Max Hold Slots", 120, "Most inventory slots a launched ship's hold may have. How many barrels and crates a ship may carry is set per tier in ShipTiers.yaml. The hold travels with the ship's network data, so a very large hold costs bandwidth while the ship moves.", false, 8, 240);
            WreckRefundShare = BindServerConfig("Ships", "Wreck Refund Share", 0.5f, "Share of a ship's building materials that float free in crates when it is destroyed. Cargo is always kept. Taking a ship apart with the hammer always refunds everything.", false, 0f, 1f);
            LengthPerMast = BindServerConfig("Ships", "Length Per Mast", 12f, "Metres of a ship's length each mast needs. A ship takes one mast for every this many metres, up to three, and its masts stand at least half this far apart.", false, 4f, 40f);
            LengthPerTurret = BindServerConfig("Ships", "Length Per Turret", 9f, "Metres of a ship's length each turret needs. A ship takes one turret for every this many metres, up to four; a shorter ship takes none.", false, 4f, 40f);
            TurretRange = BindServerConfig("Ships", "Turret Range", 40f, "How far, in metres, a ship's turrets look for enemies and shoot.", false, 10f, 100f);
            TurretsNeedAmmo = BindServerConfig("Ships", "Turrets Need Ammo", true, "Whether turrets fire ammunition from the ship's hold. Off, each turret fires its own tier's ballista missile without taking any.");
            OarSpeed = BindServerConfig("Ships", "Oar Speed", 2.5f, "How many times as fast a ship with a full set of oars goes at its slowest speed ahead, and backing, as one without. Fewer oars than its length has room for give a share of it. A ship keeps the speed it was launched with.", false, 1f, 5f);
            LengthPerLadder = BindServerConfig("Ships", "Length Per Ladder", 14f, "Every ship takes a ladder on each side, and one more on each side for every this many metres of its length, up to three a side.", false, 4f, 40f);
        }

        // Every overload below marks the entry IsAdminOnly, which is what makes Jotunn's
        // SynchronizationManager push the server's value to every client. Use cfg.Bind directly for
        // anything that is genuinely per-machine (UI, logging, client-side toggles).
        //
        // The numeric overloads come in two shapes: pass a min and max for the common bounded case, or
        // pass an AcceptableValueBase (null for unbounded) when a range is wrong for the setting.

        /// <summary>
        /// Binds a server-synced bool.
        /// </summary>
        /// <param name="category">Config file section.</param>
        /// <param name="key">Entry name within the section.</param>
        /// <param name="value">Default value.</param>
        /// <param name="description">Shown in the config file and the Configuration Manager.</param>
        /// <param name="acceptableValues">Optional constraint. Normally null for a bool.</param>
        /// <param name="advanced">Hides the entry behind the Advanced toggle.</param>
        public static ConfigEntry<bool> BindServerConfig(string category, string key, bool value, string description, AcceptableValueBase acceptableValues = null, bool advanced = false) {
            return cfg.Bind(category, key, value,
                new ConfigDescription(description,
                    acceptableValues,
                new ConfigurationManagerAttributes { IsAdminOnly = true, IsAdvanced = advanced })
                );
        }

        /// <summary>
        /// Binds a server-synced int constrained to a range.
        /// </summary>
        /// <param name="category">Config file section.</param>
        /// <param name="key">Entry name within the section.</param>
        /// <param name="value">Default value.</param>
        /// <param name="description">Shown in the config file and the Configuration Manager.</param>
        /// <param name="advanced">Hides the entry behind the Advanced toggle.</param>
        /// <param name="valMin">Lowest accepted value.</param>
        /// <param name="valMax">Highest accepted value.</param>
        public static ConfigEntry<int> BindServerConfig(string category, string key, int value, string description, bool advanced = false, int valMin = 0, int valMax = 150) {
            return cfg.Bind(category, key, value,
                new ConfigDescription(description,
                new AcceptableValueRange<int>(valMin, valMax),
                new ConfigurationManagerAttributes { IsAdminOnly = true, IsAdvanced = advanced })
                );
        }

        /// <summary>
        /// Binds a server-synced int with an explicit constraint. Pass null for an unbounded value.
        /// </summary>
        /// <param name="category">Config file section.</param>
        /// <param name="key">Entry name within the section.</param>
        /// <param name="value">Default value.</param>
        /// <param name="description">Shown in the config file and the Configuration Manager.</param>
        /// <param name="acceptableValues">Constraint to apply, or null for no constraint.</param>
        /// <param name="advanced">Hides the entry behind the Advanced toggle.</param>
        public static ConfigEntry<int> BindServerConfig(string category, string key, int value, string description, AcceptableValueBase acceptableValues, bool advanced = false) {
            return cfg.Bind(category, key, value,
                new ConfigDescription(description,
                acceptableValues,
                new ConfigurationManagerAttributes { IsAdminOnly = true, IsAdvanced = advanced })
                );
        }

        /// <summary>
        /// Binds a server-synced float constrained to a range.
        /// </summary>
        /// <param name="category">Config file section.</param>
        /// <param name="key">Entry name within the section.</param>
        /// <param name="value">Default value.</param>
        /// <param name="description">Shown in the config file and the Configuration Manager.</param>
        /// <param name="advanced">Hides the entry behind the Advanced toggle.</param>
        /// <param name="valMin">Lowest accepted value.</param>
        /// <param name="valMax">Highest accepted value.</param>
        public static ConfigEntry<float> BindServerConfig(string category, string key, float value, string description, bool advanced = false, float valMin = 0, float valMax = 150) {
            return cfg.Bind(category, key, value,
                new ConfigDescription(description,
                new AcceptableValueRange<float>(valMin, valMax),
                new ConfigurationManagerAttributes { IsAdminOnly = true, IsAdvanced = advanced })
                );
        }

        /// <summary>
        /// Binds a server-synced float with an explicit constraint. Pass null for an unbounded value.
        /// </summary>
        /// <param name="category">Config file section.</param>
        /// <param name="key">Entry name within the section.</param>
        /// <param name="value">Default value.</param>
        /// <param name="description">Shown in the config file and the Configuration Manager.</param>
        /// <param name="acceptableValues">Constraint to apply, or null for no constraint.</param>
        /// <param name="advanced">Hides the entry behind the Advanced toggle.</param>
        public static ConfigEntry<float> BindServerConfig(string category, string key, float value, string description, AcceptableValueBase acceptableValues, bool advanced = false) {
            return cfg.Bind(category, key, value,
                new ConfigDescription(description,
                acceptableValues,
                new ConfigurationManagerAttributes { IsAdminOnly = true, IsAdvanced = advanced })
                );
        }

        /// <summary>
        /// Binds a server-synced string, optionally restricted to a fixed list of values.
        /// </summary>
        /// <param name="category">Config file section.</param>
        /// <param name="key">Entry name within the section.</param>
        /// <param name="value">Default value.</param>
        /// <param name="description">Shown in the config file and the Configuration Manager.</param>
        /// <param name="acceptableValues">Allowed values, or null to accept anything.</param>
        /// <param name="advanced">Hides the entry behind the Advanced toggle.</param>
        public static ConfigEntry<string> BindServerConfig(string category, string key, string value, string description, AcceptableValueList<string> acceptableValues = null, bool advanced = false) {
            return cfg.Bind(category, key, value,
                new ConfigDescription(
                    description,
                    acceptableValues,
                new ConfigurationManagerAttributes { IsAdminOnly = true, IsAdvanced = advanced })
                );
        }
    }
}
