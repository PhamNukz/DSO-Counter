#!/usr/bin/env bash
# Compila DSOCounter.exe. En Ubuntu: sudo apt-get install mono-mcs libmono-system-windows-forms4.0-cil libmono-system-web-extensions4.0-cil
set -euo pipefail
cd "$(dirname "$0")"
r=(-r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Web.Extensions.dll -r:System.Core.dll)
for f in panel.png cajon.png ranura.png ranura-no.png ranura-si.png rondas.html icono.ico; do r+=("-resource:$f,$f"); done
mcs -codepage:utf8 -langversion:7 -target:winexe -optimize+ -win32icon:icono.ico -out:DSOCounter.exe "${r[@]}" DSOCounter.cs
