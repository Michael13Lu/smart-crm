/** "system" = as on the device, until the user chooses. */
export type Theme = "light" | "dark" | "system";

export const THEME_COOKIE = "theme";
export const DARK_QUERY = "(prefers-color-scheme: dark)";

/** Runs before the page is painted, so that no white page flashes by. The example pages for clients are always light. */
export const THEME_SCRIPT = `(function(d){var m=d.cookie.match(/(?:^|; )${THEME_COOKIE}=(light|dark)/);var dark=m?m[1]==="dark":matchMedia("${DARK_QUERY}").matches;d.documentElement.dataset.theme=dark&&!/^\\/demo\\//.test(location.pathname)?"dark":"light"})(document)`;
