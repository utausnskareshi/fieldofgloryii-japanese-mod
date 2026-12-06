# Third-party notices

The MIT License in `LICENSE` covers the source code of the patch tool only. It does not cover the
translation data (`translation/`, CC BY 4.0 to the extent of the translators' rights, see
`translation/LICENSE.md`), the bundled fonts (SIL Open Font License 1.1, see below), or the game itself.

## Fonts (SIL Open Font License 1.1)

The following fonts are bundled **unmodified**, taken from the official google/fonts repository
(commit 4662aa00aa3cbe69de11428b65ead922c2ab9683, see `assets/fonts/fonts.json`).
The full license texts are in `assets/fonts/licenses/` (in the release Zip: `licenses/`).
None of these fonts declares a Reserved Font Name.

| Font | Files | Copyright |
|---|---|---|
| BIZ UDPGothic | BIZUDPGothic-Regular.ttf, BIZUDPGothic-Bold.ttf | Copyright 2022 The BIZ UDGothic Project Authors (https://github.com/googlefonts/morisawa-biz-ud-mincho) (as stated in the font's OFL.txt) |
| BIZ UDPMincho | BIZUDPMincho-Bold.ttf | Copyright 2022 The BIZ UDMincho Project Authors (https://github.com/googlefonts/morisawa-biz-ud-mincho) |
| Zen Antique | ZenAntique-Regular.ttf | Copyright 2021 The Zen Antique Project Authors (https://github.com/googlefonts/zen-antique) |

The fonts may not be sold by themselves; they are distributed here together with the patch, free of charge.

## .NET runtime and Windows Forms (MIT License)

The release executable is a self-contained .NET application. It includes the .NET runtime and
libraries and the Windows Desktop runtime (Windows Forms), Copyright (c) .NET Foundation and
Contributors, licensed under the MIT License. The release Zip contains their license files and the
.NET third-party notices, copied from the runtime packs the executable was built with
(Microsoft.NETCore.App.Runtime.win-x64 and Microsoft.WindowsDesktop.App.Runtime.win-x64):
`licenses/dotnet-runtime-LICENSE.txt`, `licenses/dotnet-runtime-THIRD-PARTY-NOTICES.txt` and
`licenses/dotnet-windowsdesktop-LICENSE.txt`.

The patch tool uses no other libraries. The translation tool (`tools/fog2jp.py`) uses only the Python
standard library; `tools/make_icons.py`, which drew the original icons in `assets/`, uses Pillow
(not distributed).

## Game

Field of Glory II: Medieval is a product of Slitherine Ltd. / Byzantine Games. This project is not
affiliated with or endorsed by them. No game files or game text are included in this repository or
its releases.
