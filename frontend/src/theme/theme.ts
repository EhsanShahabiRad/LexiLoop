export type ThemePalette = "indigo" | "emerald" | "amber";
export type ThemeMode = "light" | "dark" | "system";
export type ResolvedThemeMode = "light" | "dark";

export const themePalettes: ThemePalette[] = ["indigo", "emerald", "amber"];
export const themeModes: ThemeMode[] = ["light", "dark", "system"];

export const defaultThemePalette: ThemePalette = "indigo";
export const defaultThemeMode: ThemeMode = "system";

export const themePaletteStorageKey = "lexiloop.theme.palette";
export const themeModeStorageKey = "lexiloop.theme.mode";
export const systemThemeQuery = "(prefers-color-scheme: dark)";

export function isThemePalette(value: string | null): value is ThemePalette {
  return themePalettes.includes(value as ThemePalette);
}

export function isThemeMode(value: string | null): value is ThemeMode {
  return themeModes.includes(value as ThemeMode);
}

export function resolveThemeMode(
  mode: ThemeMode,
  systemPrefersDark: boolean,
): ResolvedThemeMode {
  return mode === "system" ? (systemPrefersDark ? "dark" : "light") : mode;
}
