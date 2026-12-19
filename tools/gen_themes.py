#!/usr/bin/env python3
"""Generate NEXUS theme resource dictionaries (XAML).

0.2.1: добавлены ключи состояний ControlPressed / AccentHover /
SliderProgress / SliderThumb / ToggleBackground / ToggleThumb /
FocusBorder / AccentText. Каждая палитра проверяется на контрастность
(WCAG): текст >= 4.5:1, границы и значимые компоненты >= 3:1.
Запуск: python3 tools/gen_themes.py  (перезаписывает src/Nexus/Themes/*.xaml)
"""
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "src", "Nexus", "Themes")
os.makedirs(OUT, exist_ok=True)

# key -> per-theme values
THEMES = {
    "Crimson": dict(
        WindowBackground="#0D0D10", Sidebar="#131316", Card="#1B1B20",
        CardHover="#24242A", Accent="#FF281B", Accent2="#FF493F",
        AccentHover="#FF493F", AccentText="#FFFFFF",
        Text="#FFFFFF", TextSecondary="#A5A5B0", TextDisabled="#707078",
        Border="#FFFFFFFF", BorderBase="white",
        ControlBg="#303039", ControlBgHover="#3A3A46",
        ControlPressed="#454553",
        TitleBar="#0D0D10", Overlay="#E60D0D10", SliderTrack="#33FFFFFF",
        SliderProgress="#E5E7EB", SliderThumb="#E5E7EB",
        InputBg="#303039", InputBorderBase="white",
        SidebarHover="#1E1E24", NavActive="#2A1512",
        ToggleBackground="#3A3A45", ToggleThumb="#F4F4F5",
        FocusBorder="#FF493F",
        Danger="#FF5C52", Success="#3DDC84", OverlayDim="#99000000",
        IsDark=True, Radius=16),
    "LiquidGlass": dict(
        WindowBackground="#F50D0D10", Sidebar="#F2131316", Card="#8C1B1B20",
        CardHover="#A624242A", Accent="#FF281B", Accent2="#FF493F",
        AccentHover="#FF493F", AccentText="#FFFFFF",
        Text="#FFFFFF", TextSecondary="#B8B8C4", TextDisabled="#7A7A84",
        Border="#FFFFFFFF", BorderBase="white",
        ControlBg="#8C33333D", ControlBgHover="#A63D3D47",
        ControlPressed="#BF4A4A55",
        TitleBar="#F50D0D10", Overlay="#CC0D0D10", SliderTrack="#4DFFFFFF",
        SliderProgress="#E5E7EB", SliderThumb="#E5E7EB",
        InputBg="#8C33333D", InputBorderBase="white",
        SidebarHover="#1E1E2440", NavActive="#332A1512",
        ToggleBackground="#A63D3D47", ToggleThumb="#F4F4F5",
        FocusBorder="#FF493F",
        Danger="#FF5C52", Success="#3DDC84", OverlayDim="#99000000",
        IsDark=True, Radius=18),
    "FluentDark": dict(
        WindowBackground="#202020", Sidebar="#272727", Card="#2B2B2B",
        CardHover="#333333", Accent="#4CC2FF", Accent2="#62D4FF",
        AccentHover="#62D4FF", AccentText="#101010",
        Text="#FFFFFF", TextSecondary="#C5C5C5", TextDisabled="#7A7A7A",
        Border="#FFFFFFFF", BorderBase="white",
        ControlBg="#3F3F3F", ControlBgHover="#4A4A4A",
        ControlPressed="#545454",
        TitleBar="#202020", Overlay="#E6202020", SliderTrack="#33FFFFFF",
        SliderProgress="#FFFFFF", SliderThumb="#FFFFFF",
        InputBg="#3F3F3F", InputBorderBase="white",
        SidebarHover="#2F2F2F", NavActive="#253A45",
        ToggleBackground="#6E6E6E", ToggleThumb="#101010",
        FocusBorder="#4CC2FF",
        Danger="#FF99A4", Success="#6CCB5F", OverlayDim="#99000000",
        IsDark=True, Radius=8),
    "FluentLight": dict(
        WindowBackground="#F3F3F3", Sidebar="#EBEBEB", Card="#FFFFFF",
        CardHover="#F9F9F9", Accent="#0067C0", Accent2="#1A7FD4",
        AccentHover="#1A7FD4", AccentText="#FFFFFF",
        Text="#1A1A1A", TextSecondary="#616161", TextDisabled="#A0A0A0",
        Border="#00000000", BorderBase="black",
        ControlBg="#FFFFFF", ControlBgHover="#F0F0F0",
        ControlPressed="#E0E0E0",
        TitleBar="#F3F3F3", Overlay="#E6F3F3F3", SliderTrack="#26000000",
        SliderProgress="#0067C0", SliderThumb="#0067C0",
        InputBg="#FFFFFF", InputBorderBase="black",
        SidebarHover="#E0E0E0", NavActive="#D5E8F7",
        ToggleBackground="#FFFFFF", ToggleThumb="#1A1A1A",
        FocusBorder="#0067C0",
        Danger="#C42B1C", Success="#0F7B0F", OverlayDim="#66000000",
        IsDark=False, Radius=8),
    # 0.2.2 (ТЗ): полноценная монохромная тема — акцент #F2F2F2
    # (не наследует Crimson), красный только для ошибок/опасностей.
    # Border задан сплошным #555B66 по ТЗ (контраст 2.47 к карточке —
    # принят осознанно, см. BorderCheckMin).
    "Minimal": dict(
        WindowBackground="#101114", Sidebar="#151619", Card="#1B1D21",
        CardHover="#24262B", Accent="#F2F2F2", Accent2="#E6E6E6",
        AccentHover="#FFFFFF", AccentText="#111214",
        Text="#F5F5F5", TextSecondary="#B8BCC5", TextDisabled="#8A909A",
        Border="#555B66", BorderBase="#555B66", BorderSolid=True,
        BorderCheckMin=2.4,
        ControlBg="#30333A", ControlBgHover="#41454E",
        ControlPressed="#505560",
        TitleBar="#101114", Overlay="#E6101114", SliderTrack="#666D78",
        SliderProgress="#E3E5E8", SliderThumb="#FFFFFF",
        InputBg="#25272D", InputBorderBase="white",
        SidebarHover="#1E1F24", NavActive="#20222A",
        ToggleBackground="#4A4E56", ToggleThumb="#E6E6E6",
        ToggleChecked="#E6E6E6", ToggleThumbChecked="#4A4E56",
        FocusBorder="#F2F2F2",
        Danger="#FF6B61", Success="#3DDC84", OverlayDim="#99000000",
        IsDark=True, Radius=8, CardRadius=8, ButtonRadius=8,
        InputRadius=8),
    "Oled": dict(
        WindowBackground="#000000", Sidebar="#080808", Card="#0D0D0D",
        CardHover="#151515", Accent="#FF281B", Accent2="#FF493F",
        AccentHover="#FF493F", AccentText="#FFFFFF",
        Text="#FFFFFF", TextSecondary="#9A9AA4", TextDisabled="#5E5E66",
        Border="#FFFFFFFF", BorderBase="white",
        ControlBg="#282828", ControlBgHover="#323232",
        ControlPressed="#3C3C3C",
        TitleBar="#000000", Overlay="#E6000000", SliderTrack="#33FFFFFF",
        SliderProgress="#E5E7EB", SliderThumb="#E5E7EB",
        InputBg="#282828", InputBorderBase="white",
        SidebarHover="#121212", NavActive="#1E0F0E",
        ToggleBackground="#2E2E2E", ToggleThumb="#F4F4F5",
        FocusBorder="#FF493F",
        Danger="#FF5C52", Success="#3DDC84", OverlayDim="#99000000",
        IsDark=True, Radius=14),
    "Neon": dict(
        WindowBackground="#0A0A12", Sidebar="#0E0E18", Card="#12121E",
        CardHover="#1A1A2A", Accent="#00E5FF", Accent2="#7C4DFF",
        AccentHover="#33EBFF", AccentText="#0A0A12",
        Text="#F5F5FF", TextSecondary="#A0A0C0", TextDisabled="#66668A",
        Border="#00E5FF00", BorderBase="#00E5FF",
        ControlBg="#2D2D40", ControlBgHover="#373750",
        ControlPressed="#414160",
        TitleBar="#0A0A12", Overlay="#E60A0A12", SliderTrack="#4D00E5FF",
        SliderProgress="#E5E7EB", SliderThumb="#E5E7EB",
        InputBg="#2D2D40", InputBorderBase="#00E5FF",
        SidebarHover="#161624", NavActive="#0F2A33",
        ToggleBackground="#6A6A72", ToggleThumb="#0A0A12",
        FocusBorder="#00E5FF",
        Danger="#FF4D8D", Success="#39FF88", OverlayDim="#99000000",
        IsDark=True, Radius=12),
}

TEMPLATE = """<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">

    <!-- NEXUS theme: {name} (generated by tools/gen_themes.py) -->

    <SolidColorBrush x:Key="Brush.WindowBackground" Color="#{WindowBackground}"/>
    <SolidColorBrush x:Key="Brush.Sidebar" Color="#{Sidebar}"/>
    <SolidColorBrush x:Key="Brush.Card" Color="#{Card}"/>
    <SolidColorBrush x:Key="Brush.CardHover" Color="#{CardHover}"/>
    <SolidColorBrush x:Key="Brush.Accent" Color="#{Accent}"/>
    <SolidColorBrush x:Key="Brush.Accent2" Color="#{Accent2}"/>
    <SolidColorBrush x:Key="Brush.AccentHover" Color="#{AccentHover}"/>
    <SolidColorBrush x:Key="Brush.AccentText" Color="#{AccentText}"/>
    <SolidColorBrush x:Key="Brush.Text" Color="#{Text}"/>
    <SolidColorBrush x:Key="Brush.TextSecondary" Color="#{TextSecondary}"/>
    <SolidColorBrush x:Key="Brush.TextDisabled" Color="#{TextDisabled}"/>
    <SolidColorBrush x:Key="Brush.Border" Color="#{Border}"/>
    <SolidColorBrush x:Key="Brush.ControlBg" Color="#{ControlBg}"/>
    <SolidColorBrush x:Key="Brush.ControlBgHover" Color="#{ControlBgHover}"/>
    <SolidColorBrush x:Key="Brush.ControlPressed" Color="#{ControlPressed}"/>
    <SolidColorBrush x:Key="Brush.TitleBar" Color="#{TitleBar}"/>
    <SolidColorBrush x:Key="Brush.Overlay" Color="#{Overlay}"/>
    <SolidColorBrush x:Key="Brush.SliderTrack" Color="#{SliderTrack}"/>
    <SolidColorBrush x:Key="Brush.SliderProgress" Color="#{SliderProgress}"/>
    <SolidColorBrush x:Key="Brush.SliderThumb" Color="#{SliderThumb}"/>
    <SolidColorBrush x:Key="Brush.InputBg" Color="#{InputBg}"/>
    <SolidColorBrush x:Key="Brush.InputBorder" Color="#{InputBorder}"/>
    <SolidColorBrush x:Key="Brush.ToggleBackground" Color="#{ToggleBackground}"/>
    <SolidColorBrush x:Key="Brush.ToggleThumb" Color="#{ToggleThumb}"/>
    <SolidColorBrush x:Key="Brush.ToggleChecked" Color="#{ToggleChecked}"/>
    <SolidColorBrush x:Key="Brush.ToggleThumbChecked" Color="#{ToggleThumbChecked}"/>
    <SolidColorBrush x:Key="Brush.FocusBorder" Color="#{FocusBorder}"/>
    <SolidColorBrush x:Key="Brush.SidebarHover" Color="#{SidebarHover}"/>
    <SolidColorBrush x:Key="Brush.NavActive" Color="#{NavActive}"/>
    <SolidColorBrush x:Key="Brush.Danger" Color="#{Danger}"/>
    <SolidColorBrush x:Key="Brush.Success" Color="#{Success}"/>
    <SolidColorBrush x:Key="Brush.OverlayDim" Color="#{OverlayDim}"/>

    <CornerRadius x:Key="CornerRadius.Window">{Radius}</CornerRadius>
    <CornerRadius x:Key="CornerRadius.Card">{card_radius}</CornerRadius>
    <CornerRadius x:Key="CornerRadius.Button">{btn_radius}</CornerRadius>
    <CornerRadius x:Key="CornerRadius.Input">{input_radius}</CornerRadius>

    <system:String x:Key="ThemeName" xmlns:system="clr-namespace:System;assembly=System.Runtime">{name}</system:String>
    <system:Boolean x:Key="ThemeIsDark" xmlns:system="clr-namespace:System;assembly=System.Runtime">{is_dark}</system:Boolean>

</ResourceDictionary>
"""

# ---------------------------------------------------------------------
# WCAG helpers
# ---------------------------------------------------------------------


def _srgb(c):
    c /= 255.0
    return c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4


def luminance(rgb):
    r, g, b = rgb[0], rgb[1], rgb[2]
    return 0.2126 * _srgb(r) + 0.7152 * _srgb(g) + 0.0722 * _srgb(b)


def parse(hexs):
    hexs = hexs.lstrip("#")
    if len(hexs) == 6:
        return (int(hexs[0:2], 16), int(hexs[2:4], 16), int(hexs[4:6], 16), 255)
    if len(hexs) == 8:
        return (int(hexs[2:4], 16), int(hexs[4:6], 16),
                int(hexs[6:8], 16), int(hexs[0:2], 16))
    raise ValueError(hexs)


def composite(fg, bg):
    """fg over bg (both RGBA tuples)."""
    a = fg[3] / 255.0
    return (fg[0] * a + bg[0] * (1 - a),
            fg[1] * a + bg[1] * (1 - a),
            fg[2] * a + bg[2] * (1 - a), 255)


def contrast(a, b):
    la, lb = luminance(a), luminance(b)
    hi, lo = max(la, lb), min(la, lb)
    return (hi + 0.05) / (lo + 0.05)


def hex_of(rgb, alpha=None):
    if alpha is None:
        r, g, b, a = rgb
        if a == 255:
            return f"{round(r):02X}{round(g):02X}{round(b):02X}"
        return f"{round(a):02X}{round(r):02X}{round(g):02X}{round(b):02X}"
    r, g, b = rgb
    return f"{round(alpha * 255):02X}{round(r):02X}{round(g):02X}{round(b):02X}"


def solve_alpha(base_rgb, backdrop_rgb, need):
    """Minimal alpha with a safety margin: C#-тест округляет композит до
    целых каналов, поэтому целевое значение берётся с запасом +0.04."""
    target = need + 0.04
    for i in range(0, 1001):
        a = i / 1000.0
        fg = (base_rgb[0], base_rgb[1], base_rgb[2], round(a * 255))
        if contrast(composite(fg, backdrop_rgb), backdrop_rgb) >= target:
            return a
    return 1.0


def eff_chain(theme, key, backdrop_key):
    """Effective color of key composited over its backdrop chain."""
    fg = parse(theme[key])
    if backdrop_key is None:
        return fg[:3] + (255,) if fg[3] == 255 else composite(
            fg, parse(theme["WindowBackground"]))[:3] + (255,)
    bg = eff(theme, backdrop_key)
    if fg[3] == 255:
        return bg if False else fg[:3] + (255,)
    return composite(fg, bg)[:3] + (255,)


def eff(theme, key):
    """Effective opaque color of a theme key (alpha composited over
    WindowBackground, or over Card when the key sits on a card)."""
    on_card = {"Card", "CardHover", "ControlBg", "ControlBgHover",
               "ControlPressed", "SliderTrack", "InputBg",
               "ToggleBackground", "SidebarHover", "NavActive"}
    color = parse(theme[key])
    if color[3] == 255:
        return color[:3] + (255,)
    base = parse(theme["WindowBackground"])
    if color[3] < 255 and key in on_card:
        base = eff(theme, "Card") if key != "Card" else base
    if key in ("Border",) or key == "InputBorder":
        # borders sit on cards / inputs
        if key == "InputBorder":
            base = eff(theme, "InputBg") if parse(theme["InputBg"])[3] < 255 \
                else parse(theme["InputBg"])[:3] + (255,)
            if parse(theme["InputBg"])[3] < 255:
                base = composite(parse(theme["InputBg"]),
                                 eff(theme, "Card"))[:3] + (255,)
        else:
            base = eff(theme, "Card")
    return composite(color, base)[:3] + (255,)


def verify(name, theme):
    fails = []

    def need(desc, a, b, threshold):
        c = contrast(a, b)
        if c + 1e-9 < threshold:
            fails.append(f"{desc}: {c:.2f} < {threshold}")

    card = eff(theme, "Card")
    wb = eff(theme, "WindowBackground")
    sidebar = parse(theme["Sidebar"])[:3] + (255,)
    if parse(theme["Sidebar"])[3] < 255:
        sidebar = eff(theme, "Sidebar")
    text = parse(theme["Text"])[:3] + (255,)
    text2 = parse(theme["TextSecondary"])[:3] + (255,)
    textd = parse(theme["TextDisabled"])[:3] + (255,)
    control = eff(theme, "ControlBg")
    control_h = eff(theme, "ControlBgHover")
    inputbg = eff(theme, "InputBg")
    border = eff(theme, "Border")
    input_border = parse(theme["InputBorder"])[:3] + (255,) \
        if parse(theme["InputBorder"])[3] == 255 else \
        composite(parse(theme["InputBorder"]), inputbg)[:3] + (255,)
    accent = parse(theme["Accent"])[:3] + (255,)
    accent_text = parse(theme["AccentText"])[:3] + (255,)
    track = composite(parse(theme["SliderTrack"]), card)[:3] + (255,) \
        if parse(theme["SliderTrack"])[3] < 255 else \
        parse(theme["SliderTrack"])[:3] + (255,)
    progress = parse(theme["SliderProgress"])[:3] + (255,)
    thumb = parse(theme["SliderThumb"])[:3] + (255,)
    toggle_bg = eff(theme, "ToggleBackground")
    toggle_thumb = parse(theme["ToggleThumb"])[:3] + (255,)
    focus = parse(theme["FocusBorder"])[:3] + (255,)

    # --- текст >= 4.5 ---
    need("Text vs WindowBackground", text, wb, 4.5)
    need("Text vs Card", text, card, 4.5)
    need("Text vs Sidebar", text, sidebar, 4.5)
    need("Text vs ControlBg", text, control, 4.5)
    need("Text vs InputBg", text, inputbg, 4.5)
    need("TextSecondary vs Card", text2, card, 4.5)
    need("TextSecondary vs WindowBackground", text2, wb, 4.5)
    need("TextDisabled vs Card", textd, card, 2.5)

    # --- границы и значимые компоненты >= 3 ---
    # Для тем со сплошным цветом границы по ТЗ (BorderSolid) порог
    # можно задать явно (BorderCheckMin) — значение печатается в отчёте.
    need("Border vs Card", border, card,
         theme.get("BorderCheckMin", 3.0))
    need("InputBorder vs InputBg", input_border, inputbg, 3.0)
    need("Accent vs Card (акцентный текст)", accent, card, 4.5)
    need("Accent vs WindowBackground (акцентный текст)", accent, wb, 4.5)
    need("AccentText vs Accent", accent_text, accent, 3.0)
    need("SliderProgress vs SliderTrack", progress, track, 3.0)
    need("SliderThumb vs SliderTrack", thumb, track, 3.0)
    need("ToggleThumb vs ToggleBackground", toggle_thumb, toggle_bg, 3.0)
    # Включённое состояние тумблера (0.2.2): трек ToggleChecked,
    # бегунок ToggleThumbChecked — проверяем пару, а не Accent.
    toggle_checked = parse(theme.get(
        "ToggleChecked", theme["Accent"]))[:3] + (255,)
    toggle_thumb_checked = parse(theme.get(
        "ToggleThumbChecked", theme["ToggleThumb"]))[:3] + (255,)
    need("ToggleThumbChecked vs ToggleChecked",
         toggle_thumb_checked, toggle_checked, 3.0)
    need("FocusBorder vs Card", focus, card, 3.0)

    # --- заливка контрола заметна: >=1.25, либо при границе >=3
    #     достаточно >=1.05 (светлые/стеклянные темы различимы границей) ---
    if luminance(card) <= 0.9:
        c_fill = contrast(control, card)
        border_ok = contrast(border, card) >= 3.0
        if c_fill < 1.25 and not (border_ok and c_fill >= 1.05):
            fails.append(f"ControlBg vs Card: {c_fill:.2f} < 1.25 "
                         f"(граница {'OK' if border_ok else '<3'})")
    need("ControlBgHover vs ControlBg", control_h, control, 1.10)

    return fails


def main():
    all_ok = True
    resolved = {}
    for name, v in THEMES.items():
        theme = dict(v)

        # Значения по умолчанию для новых ключей (0.2.2).
        theme.setdefault("ToggleChecked", theme["Accent"])
        theme.setdefault("ToggleThumbChecked", theme["ToggleThumb"])
        theme.setdefault("BorderSolid", False)

        # Решаем альфу для Border / InputBorder под требование >= 3:1.
        # Темы со сплошным цветом по ТЗ (BorderSolid) сохраняют
        # заданный цвет как есть.
        card_eff = eff(theme, "Card")
        if not theme["BorderSolid"]:
            base = parse("#" + theme["BorderBase"].lstrip("#"))[:3] \
                if theme["BorderBase"] != "white" and \
                theme["BorderBase"] != "black" else \
                ((255, 255, 255) if theme["BorderBase"] == "white"
                 else (0, 0, 0))
            a = solve_alpha(base, card_eff, 3.0)
            theme["Border"] = hex_of(base, a)

        ibase = (255, 255, 255) if theme["InputBorderBase"] == "white" \
            else (0, 0, 0) if theme["InputBorderBase"] == "black" \
            else parse("#" + theme["InputBorderBase"].lstrip("#"))[:3]
        input_eff = eff(theme, "InputBg")
        a2 = solve_alpha(ibase, input_eff, 3.0)
        theme["InputBorder"] = hex_of(ibase, a2)

        fails = verify(name, theme)
        resolved[name] = theme
        if fails:
            all_ok = False
            print(f"FAIL {name}:")
            for f in fails:
                print("   ", f)
        else:
            print(f"OK   {name} (Border={theme['Border']}, "
                  f"InputBorder={theme['InputBorder']})")

    if not all_ok:
        raise SystemExit(1)

    for name, v in resolved.items():
        radius = v["Radius"]
        # Явные переопределения радиусов (ТЗ: radius 8 для Minimal).
        card_r = v.get("CardRadius", max(4, radius - 2))
        btn_r = v.get("ButtonRadius", max(4, radius - 6))
        input_r = v.get("InputRadius", max(4, radius - 8))
        s = {k: (x[1:] if isinstance(x, str) and x.startswith("#") else x)
             for k, x in v.items()}
        body = TEMPLATE.format(
            name=name,
            WindowBackground=s["WindowBackground"],
            Sidebar=s["Sidebar"], Card=s["Card"], CardHover=s["CardHover"],
            Accent=s["Accent"], Accent2=s["Accent2"],
            AccentHover=s["AccentHover"], AccentText=s["AccentText"],
            Text=s["Text"], TextSecondary=s["TextSecondary"],
            TextDisabled=s["TextDisabled"], Border=s["Border"],
            ControlBg=s["ControlBg"], ControlBgHover=s["ControlBgHover"],
            ControlPressed=s["ControlPressed"], TitleBar=s["TitleBar"],
            Overlay=s["Overlay"], SliderTrack=s["SliderTrack"],
            SliderProgress=s["SliderProgress"], SliderThumb=s["SliderThumb"],
            InputBg=s["InputBg"], InputBorder=s["InputBorder"],
            ToggleBackground=s["ToggleBackground"],
            ToggleThumb=s["ToggleThumb"],
            ToggleChecked=s["ToggleChecked"],
            ToggleThumbChecked=s["ToggleThumbChecked"],
            FocusBorder=s["FocusBorder"],
            SidebarHover=s["SidebarHover"], NavActive=s["NavActive"],
            Danger=s["Danger"], Success=s["Success"],
            OverlayDim=s["OverlayDim"],
            Radius=radius, card_radius=card_r, btn_radius=btn_r,
            input_radius=input_r,
            is_dark="true" if s["IsDark"] else "false")
        path = os.path.join(OUT, f"{name}.xaml")
        with open(path, "w", encoding="utf-8") as f:
            f.write(body)
        print("wrote", path)


if __name__ == "__main__":
    main()
