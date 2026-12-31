#!/usr/bin/env bash
# Rebuilds src/Klyroo.Form/wwwroot/klyroo-form.css: the Tailwind theme variables and the utility classes that the Razor and C# sources
# of src/Klyroo.Form use, without the preflight (klyroo.css of Klyroo.UI carries it). Run it when a change adds or removes a utility
# class, and commit the result with the change. It also writes klyroo-form.theme.css, the list of those classes for an app that compiles
# Tailwind itself, and checks that compiling the list gives the same stylesheet. Only .razor and .cs files are scanned: words in the JavaScript module or the
# project file (block, inline, transform...) would otherwise become utility classes that no markup uses.
#
#   build/build-css.sh [path-to-tailwindcss-binary]
#
# The binary defaults to the one the Klyroo.UI build downloads (~/.klyroo/tailwind/4.3.5/), the version every Klyroo stylesheet is
# compiled with: building the documentation site or the playground of klyroo-stack fetches it. On another platform, pass the path
# of the tailwindcss v4.3.5 binary for it.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
tw="${1:-$HOME/.klyroo/tailwind/4.3.5/tailwindcss-linux-x64}"
[[ -x "$tw" ]] || { echo "Tailwind binary not found: $tw" >&2; exit 1; }
input="$(mktemp --suffix=.css)"
check="$(mktemp --suffix=.css)"
trap 'rm -f "$input" "$check"' EXIT
cat > "$input" <<CSS
@layer theme, base, components, utilities;
@import 'tailwindcss/theme.css' layer(theme);
@import 'tailwindcss/utilities.css' layer(utilities) source(none);
@source '$here/src/Klyroo.Form/**/*.{razor,cs}';
CSS
(cd "$here" && "$tw" -i "$input" -o src/Klyroo.Form/wwwroot/klyroo-form.css --minify)

wwwroot="$here/src/Klyroo.Form/wwwroot"
node "$here/build/theme-from-css.mjs" "$wwwroot/klyroo-form.css" "$wwwroot/klyroo-form.theme.css"
cat > "$input" <<CSS
@layer theme, base, components, utilities;
@import 'tailwindcss/theme.css' layer(theme);
@import 'tailwindcss/utilities.css' layer(utilities) source(none);
@import '$wwwroot/klyroo-form.theme.css';
CSS
(cd "$here" && "$tw" -i "$input" -o "$check" --minify)
cmp "$check" "$wwwroot/klyroo-form.css" || { echo "klyroo-form.theme.css does not give the classes of klyroo-form.css." >&2; exit 1; }
