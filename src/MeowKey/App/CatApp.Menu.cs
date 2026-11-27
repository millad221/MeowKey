using MeowKey.Core.Cat;
using MeowKey.Core.Desk;
using MeowKey.Localization;
using MeowKey.Platform;
using static MeowKey.Platform.Win32;

namespace MeowKey.App;

/// <summary>Right-click / tray menu (native Win32, right-to-left in Persian).</summary>
internal sealed partial class CatApp
{
    private const int IdShow = 100, IdSettings = 101, IdLock = 102, IdPrivacy = 103, IdPerf = 104;
    private const int IdSizeBase = 110, IdOpacityBase = 120;
    private const int IdMouseLeft = 130, IdGreen = 131, IdTopMost = 132, IdSounds = 133, IdAutostart = 134, IdAdmin = 135, IdRoam = 136;
    private const int IdThemeBase = 150, IdExit = 199, IdCatBase = 200, IdLangBase = 1000, IdLangCount = 100;

    private static readonly float[] Sizes = [0.6f, 0.85f, 1.1f, 1.4f];
    private static readonly string[] SizeKeys = ["size.s", "size.m", "size.l", "size.xl"];
    private static readonly float[] Opacities = [1f, 0.8f, 0.6f, 0.4f];

    public void ShowMenu(int x, int y)
    {
        bool rtl = Strings.Rtl;
        uint baseFlags = rtl ? MFT_RIGHTORDER | MFT_RIGHTJUSTIFY : 0;
        var cats = _library.List();
        nint menu = CreatePopupMenu();

        void Item(nint m, int id, string key, bool check = false, bool enabled = true) =>
            AppendMenuW(m, baseFlags | MF_STRING | (check ? MF_CHECKED : 0) | (enabled ? 0 : MF_GRAYED), (nuint)id, Strings.T(key));
        void Text(nint m, int id, string text, bool check) =>
            AppendMenuW(m, baseFlags | MF_STRING | (check ? MF_CHECKED : 0), (nuint)id, text);
        void Sep(nint m) => AppendMenuW(m, MF_SEPARATOR, 0, "");
        nint Sub(string key)
        {
            nint s = CreatePopupMenu();
            AppendMenuW(menu, baseFlags | MF_POPUP, (nuint)s, Strings.T(key));
            return s;
        }

        Item(menu, IdShow, _s.Hidden ? "show" : "hide");
        Item(menu, IdSettings, "settings");
        Item(menu, IdRoam, "roam", _s.Roam);
        Sep(menu);

        nint catMenu = Sub("cat");
        for (int i = 0; i < cats.Count; i++)
            Text(catMenu, IdCatBase + i, cats[i].IsPreset ? Strings.T("breed." + cats[i].Id, cats[i].NameEn) : cats[i].NameEn, cats[i].Id == _s.CatId);

        nint themeMenu = Sub("theme");
        for (int i = 0; i < DeskTheme.Presets.Count; i++)
        {
            var t = DeskTheme.Presets[i];
            Text(themeMenu, IdThemeBase + i, Strings.T("theme." + t.Id), t.Id == _s.DeskTheme);
        }
        Sep(menu);

        Item(menu, IdLock, "lock", _s.Locked);
        Item(menu, IdPrivacy, "privacy", _s.Privacy);
        Item(menu, IdPerf, "perf", _s.ShowPerf);
        nint sizeMenu = Sub("size");
        for (int i = 0; i < Sizes.Length; i++)
            Text(sizeMenu, IdSizeBase + i, Strings.T(SizeKeys[i]), MathF.Abs(_s.Scale - Sizes[i]) < 0.01f);
        nint opMenu = Sub("opacity");
        for (int i = 0; i < Opacities.Length; i++)
            Text(opMenu, IdOpacityBase + i, $"{Opacities[i] * 100:0}%", MathF.Abs(_s.Opacity - Opacities[i]) < 0.01f);
        Item(menu, IdMouseLeft, "mouseLeft", _s.LeftHanded);
        Item(menu, IdGreen, "green", _s.GreenScreen);
        Item(menu, IdTopMost, "topmost", _s.TopMost);
        Item(menu, IdSounds, "sounds", _s.Sounds);
        Sep(menu);
        Item(menu, IdAutostart, "autostart", _s.Autostart);
        Item(menu, IdAdmin, "admin", IsUserAnAdmin(), enabled: !IsUserAnAdmin());
        nint langMenu = Sub("language");
        var languages = Strings.Available.ToList();
        for (int i = 0; i < languages.Count && i < IdLangCount; i++)
            AppendMenuW(langMenu, MF_STRING | (_s.Language == languages[i].Code ? MF_CHECKED : 0), (nuint)(IdLangBase + i), languages[i].Name);
        Sep(menu);
        Item(menu, IdExit, "exit");

        // Required so the menu closes when the user clicks elsewhere.
        SetForegroundWindow(_window.Handle);
        uint flags = TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_BOTTOMALIGN | (rtl ? TPM_LAYOUTRTL | TPM_RIGHTALIGN : 0);
        int cmd = TrackPopupMenu(menu, flags, x, y, 0, _window.Handle, 0);
        DestroyMenu(menu); // also destroys submenus
        PostMessageW(_window.Handle, 0, 0, 0);
        if (cmd != 0) Execute(cmd, cats);
    }

    private void Execute(int cmd, IReadOnlyList<CatEntry> cats)
    {
        switch (cmd)
        {
            case IdShow: ToggleVisible(); return;
            case IdSettings: OpenSettings(); return;
            case IdExit: Exit(); return;
            case IdLock: _s.Locked = !_s.Locked; break;
            case IdPrivacy: _s.Privacy = !_s.Privacy; break;
            case IdPerf: _s.ShowPerf = !_s.ShowPerf; break;
            case IdRoam: _s.Roam = !_s.Roam; break;
            case IdMouseLeft: _s.LeftHanded = !_s.LeftHanded; break;
            case IdGreen: _s.GreenScreen = !_s.GreenScreen; break;
            case IdTopMost: _s.TopMost = !_s.TopMost; break;
            case IdSounds: _s.Sounds = !_s.Sounds; break;
            case IdAutostart:
                _s.Autostart = !_s.Autostart;
                Autostart.Apply(_s.Autostart, _s.RunAsAdmin);
                break;
            case IdAdmin:
                _s.RunAsAdmin = true;
                SaveSettings();
                if (Autostart.RelaunchAsAdmin()) Exit();
                return;
            case >= IdLangBase and < IdLangBase + IdLangCount:
                var languages = Strings.Available.ToList();
                if (cmd - IdLangBase < languages.Count) _s.Language = languages[cmd - IdLangBase].Code;
                break;
            case >= IdSizeBase and < IdSizeBase + 4: _s.Scale = Sizes[cmd - IdSizeBase]; break;
            case >= IdOpacityBase and < IdOpacityBase + 4: _s.Opacity = Opacities[cmd - IdOpacityBase]; break;
            case >= IdThemeBase and < IdCatBase when cmd - IdThemeBase < DeskTheme.Presets.Count:
                SetDeskTheme(DeskTheme.Presets[cmd - IdThemeBase].Id);
                return;
            case >= IdCatBase and < IdLangBase when cmd - IdCatBase < cats.Count:
                SetCat(cats[cmd - IdCatBase].Id);
                return;
        }
        ApplySettings();
        SaveSettings();
        _settingsWindow?.Refresh();
    }
}
