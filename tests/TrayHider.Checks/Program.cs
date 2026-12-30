using TrayHider.Services;

// 不读写用户配置，不注册系统热键。用可控的注册表替身复现占用、交换、排队消息及回滚。
var n = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {++n}: {name}");
}
var config = AppConfig.FromJson("""{"HotkeyModifiers":6,"HotkeyVirtualKey":81,"RunAtStartup":true,"HideSelfTrayIcon":true,"RebuildUnsupported":["LegacyProbe.exe"]}""");
const string show = HotkeyActions.ShowMain, hide = HotkeyActions.ToggleHideWindow;
bool AllUnset(AppConfig profile) => HotkeyActions.All.All(a => profile.GetHotkey(a).IsUnassigned)
    && profile.HotkeyModifiers == 0 && profile.HotkeyVirtualKey == 0;
var noRegistration = new GlobalHotkeyManager((_, _) => throw new Exception("unexpected hotkey registration"),
    _ => throw new Exception("unexpected hotkey removal"));
var fresh = new AppConfig();
Check(noRegistration.RegisterConfigured(fresh).Count == 0 && AllUnset(fresh), "fresh profile requests no global shortcuts");
Check(AllUnset(AppConfig.FromJson("{}")) && AllUnset(AppConfig.FromJson(fresh.ToJson())),
    "empty profiles stay unassigned after normalization and reload");
var malformed = AppConfig.FromJson("""
    {"HotkeyModifiers":10,"HotkeyVirtualKey":84,"Hotkeys":{
        "ShowMain":{"Modifiers":0,"VirtualKey":0},"ToggleHideWindow":null,
        "HideAllWindows":{"Modifiers":2,"VirtualKey":16},"RestoreAllWindows":{"Modifiers":0,"VirtualKey":85}}}
    """);
Check(noRegistration.RegisterConfigured(malformed).Count == 0 && AllUnset(malformed),
    "cleared, missing, null and invalid actions do not recover old shortcuts");
Check(AllUnset(AppConfig.FromJson("""{"HotkeyVirtualKey":84}""")) &&
    AllUnset(AppConfig.FromJson("""{"HotkeyModifiers":10}""")), "partial legacy fields cannot create a shortcut");
var previous = AppConfig.FromJson("""
    {"Hotkeys":{"ShowMain":{"Modifiers":10,"VirtualKey":84},"ToggleHideWindow":{"Modifiers":10,"VirtualKey":72},
        "HideAllWindows":{"Modifiers":10,"VirtualKey":87},"RestoreAllWindows":{"Modifiers":10,"VirtualKey":85},
        "ToggleTrayIcons":{"Modifiers":10,"VirtualKey":73}}}
    """);
var legacyWin = AppConfig.FromJson("""{"HotkeyModifiers":16394,"HotkeyVirtualKey":84}""");
Check(legacyWin.GetHotkey(show) is { Modifiers: 10, VirtualKey: 84 } && legacyWin.GetHotkey(hide).IsUnassigned,
    "preserve saved legacy Ctrl + Win + T while stripping MOD_NOREPEAT");
Check(config.GetHotkey(show).Modifiers == 6 && config.GetHotkey(show).VirtualKey == 81, "custom legacy hotkey is migrated");
Check(!config.StartMinimizedToTray, "older profiles still open the main window on manual startup");
Check(config.RebuildUnsupported.SequenceEqual(new[] { "LegacyProbe", "WitchDrawer" }), "upgrade keeps learned programs and adds WitchDrawer");
config.RebuildUnsupported.Remove("WitchDrawer");
Check(!AppConfig.FromJson(config.ToJson()).RebuildUnsupported.Contains("WitchDrawer"), "migration does not re-add an unlearned program");
var slots = new Dictionary<int, (int mods, int key)>();
(int, int)? occupied = null;
var manager = new GlobalHotkeyManager((id, b) => {
    var combo = (b.Modifiers, b.VirtualKey);
    return occupied != combo && !slots.ContainsValue(combo) && slots.TryAdd(id, combo);
}, slots.Remove);
Check(manager.RegisterConfigured(previous).Count == 0 && slots.Count == 5 &&
    slots.Values.All(combo => combo.mods == 10), "upgrade preserves all five previously saved Win combinations");
manager.UnregisterAll();
Check(manager.RegisterConfigured(config).Count == 0 && slots.Count == 1, "single legacy binding registers only that action");
int showId = slots.Single(x => x.Value == (6, 81)).Key;
bool Change(string action, int mods = 0, int key = 0) => manager.TryApply(config,
    new Dictionary<string, HotkeyBinding> { [action] = new() { Modifiers = mods, VirtualKey = key } }, out _);
Check(Change(show, 8, 0x86) && manager.TryMatch(showId, 8, 0x86, out var action) && action == show, "accept Win + F23");
Check(!Change(hide, 8, 0x86) && slots.Count == 1, "reject a duplicate without changing existing registrations");
Check(Change(show) && slots.Count == 0 && !manager.TryMatch(showId, 8, 0x86, out _), "clear and ignore an already queued old hotkey");
var reloaded = AppConfig.FromJson(config.ToJson());
Check(AllUnset(reloaded) && reloaded.GetHotkey(show).ToString() == HotkeyCatalog.UnassignedText, "clear survives serialization and legacy fields");
Check(manager.RegisterConfigured(reloaded).Count == 0 && slots.Count == 0, "startup skips disabled actions without warning");
config = reloaded;
Check(Change(hide, 9, 0x87), "set a custom hotkey after reload");
var before = config.ToJson();
var registrations = new Dictionary<int, (int, int)>(slots);
occupied = (10, 0x48);
Check(!Change(hide, 10, 0x48) && config.ToJson() == before && slots.Single().Value == (9, 0x87),
    "occupied replacement preserves the old shortcut and registration");
Check(!manager.TryApply(config, previous.Hotkeys, out var error) && error.Contains(HotkeyCatalog.Title(hide)) &&
    config.ToJson() == before && registrations.Count == slots.Count && registrations.All(x => slots.GetValueOrDefault(x.Key) == x.Value),
    "conflicting batch rolls back configuration, earlier successful registrations and disabled actions");
occupied = null;
Check(manager.TryApply(config, previous.Hotkeys, out _) && slots.Count == 5 && config.GetHotkey(show).Modifiers == 10 && config.GetHotkey(show).VirtualKey == 0x54, "activate five explicitly assigned shortcuts immediately");
Check(config.RunAtStartup && config.HideSelfTrayIcon && config.RebuildUnsupported.SequenceEqual(new[] { "LegacyProbe" }), "hotkey changes leave unrelated settings untouched");
var swapped = new Dictionary<string, HotkeyBinding> { [show] = config.GetHotkey(hide).Clone(), [hide] = config.GetHotkey(show).Clone() };
Check(manager.TryApply(config, swapped, out _) && slots[showId] == (10, 0x48), "transaction permits swapping occupied actions");
Check(!Change(show, 8, 0x5B) && !Change(show, 0, 0x54) && !Change(show, 2, -1), "reject modifier-only and malformed combinations");
var scratch = System.IO.Directory.CreateTempSubdirectory("TrayHider-ConfigCheck-");
try
{
    var path = System.IO.Path.Combine(scratch.FullName, "config.json");
    var stored = AppConfig.Load(path);
    Check(noRegistration.RegisterConfigured(stored).Count == 0 && AllUnset(stored), "first launch with no config file registers no shortcuts");
    stored.StartMinimizedToTray = true;
    stored.HideSelfTrayIcon = true;
    stored.Save();
    stored = AppConfig.Load(path);
    Check(stored.HideSelfTrayIcon, "explicit profile persists and reloads");
    Check(stored.StartMinimizedToTray && !stored.RunAtStartup, "start in the tray persists independently of Windows autostart");
    var original = System.IO.File.ReadAllText(path);
    stored.HideSelfTrayIcon = false;
    stored.Save();
    Check(System.IO.File.ReadAllText(path + ".bak") == original && !AppConfig.Load(path).HideSelfTrayIcon, "atomic save preserves the previous settings file");
}
finally { scratch.Delete(true); }
UpdateFeedChecks.Run();
UpdateViewModelChecks.Run();
UpdateInstallerChecks.Run();
Console.WriteLine($"{n}/{n} core checks passed. Update checks passed.");
