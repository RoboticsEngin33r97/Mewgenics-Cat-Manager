# Third-party notices

Mewgenics Cat Manager is an unofficial fan-made tool. Mewgenics is by Edmund McMillen and Tyler Glaiel (Glaiel Games).
No game assets, art, fonts or texts are included in this repository; they are read at run time from the user's own installation.

## Code and documentation reused

### MewTree
https://github.com/TotSamiyMorzh/mewgenics-mewtree — used for: Steam/save discovery (`SaveLocator`), the house_state and
pedigree layouts, status flag meanings, the resources.gpak index layout and the GON parser (`GonParser`), and the
cat picture renderer (`src/catface.py`: SWF shape/sprite/bitmap parsing, palette.png reading, the palette shader and how
the head and family-tree rig are assembled), ported to C# in `CatManager.GameData/Swf` and `CatArt`.

```
MIT License

Copyright (c) 2026 MewTree authors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### mewgenics_analysis
https://github.com/p0lymeric/mewgenics_analysis — used for: the cat record field layout (cat.hexpat),
the pedigree hash map layout (files_pedigree.hexpat), consistency checks (dumped_save.py) and the game's COI algorithm.

```
Copyright (c) polymeric. All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## NuGet packages

| Package | License |
|---|---|
| K4os.Compression.LZ4 | MIT |
| Microsoft.Data.Sqlite (with SQLitePCLRaw / SQLite) | MIT / Apache-2.0 / public domain |
| Microsoft.Extensions.Logging.*, Microsoft.Extensions.DependencyInjection | MIT |
| CommunityToolkit.Mvvm | MIT |
| NAudio.Core, NAudio.WinMM (audio output and mixing) | MIT |
| NVorbis (Ogg Vorbis decoding of the radio songs, in memory) | MIT |
| SkiaSharp, SkiaSharp.Views.Maui (drawing in the phone app) | MIT |
| Microsoft.Maui.Controls (the phone app) | MIT |
| QRCoder (QR code for pairing a phone) | MIT |
| xunit, Microsoft.NET.Test.Sdk, coverlet.collector | Apache-2.0 / MIT |

## Consulted but not used as code

accessiblefish/mewgenics-save-editor (AGPL-3.0) was read only to cross-check facts. None of its code or bundled game data is used.
