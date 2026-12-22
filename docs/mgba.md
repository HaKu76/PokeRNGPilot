# Windows x64 · mGBA Qt 前端

先构建项目的 portable 目标。准备独立的 mGBA 0.10.5 源码目录、Qt 5.15.2 MSVC x64 和 libepoxy 1.5.10。以下命令在项目根目录运行，另需 SDL2 x64 开发包，SDL2 环境变量指向其根目录。其余三个环境变量分别指向源码、Qt 和 epoxy 安装目录。

```powershell
python tools/patch_mgba.py $env:MGBA_SRC
$env:CL='/utf-8 /MP4'
cmake -S $env:MGBA_SRC -B buildQt -G "Visual Studio 17 2022" -A x64 -DCMAKE_CONFIGURATION_TYPES=Release "-DCMAKE_PREFIX_PATH=$env:QT" "-DLUA_INCLUDE_DIR=$PWD/build/_deps/lua-src/src" "-DLUA_LIBRARY=$PWD/build/Release/pilot_lua.lib" -DBUILD_SHARED=OFF -DBUILD_STATIC=ON -DBUILD_SDL=ON "-DSDL2_INCLUDE_DIRS=$env:SDL2/include" "-DSDL2_LIBRARIES=$env:SDL2/lib/x64/SDL2.lib" -DUSE_DISCORD_RPC=OFF "-DCMAKE_C_FLAGS=/Zc:preprocessor /std:c11" "-DCMAKE_CXX_FLAGS=/EHsc /Zc:preprocessor" -Depoxy_FOUND=ON "-Depoxy_INCLUDE_DIRS=$env:EPOXY/include" "-Depoxy_LIBRARIES=$env:EPOXY/lib/epoxy.lib"
cmake --build buildQt --config Release --target updater-stub mgba-qt
New-Item -ItemType Directory -Force dist/mGBA
Copy-Item buildQt/Release/mGBA.exe,"$env:SDL2/lib/x64/SDL2.dll","$env:EPOXY/bin/epoxy-0.dll" dist/mGBA/
New-Item -ItemType File -Force dist/mGBA/portable.ini
& "$env:QT/bin/windeployqt.exe" --release --no-translations --no-compiler-runtime dist/mGBA/mGBA.exe
```

## 注意事项

Windows 版请保留 SDL2 音频后端，并将同架构的 SDL2.dll 放在 mGBA.exe 旁。正常游戏开启音频同步，关闭视频同步，跳帧设为 0，目标帧率约 59.73 FPS。

本机用日版绿宝石开场画面短测，未编入 SDL 的 Qt 构建即使不加载 Lua 也曾降至 46.8 FPS。换回 SDL 音频后，加载脚本约为 59.3–59.9 FPS。遇到持续掉速先检查音频后端和同步设置。

按住空格临时快进，松开恢复。自动驾驶快进时静音，结束后恢复原来的音量。手动快进不受影响。

## 火红、叶绿与绿宝石的 SID

TID 命中后会暂停并切到 SID。按暂停键（默认 P）继续，在博士最后一句停下，点击 **生成 SID**。

偏移值填 0 会先试按一次，按实际生成的 SID 推算偏移值，再回到原画面。未命中时最多重试 3 次，目标帧保持不变。验证通过后按 ROM 编号和修订版保存偏移值。

Debug 版在当前会话的 `sid.tsv` 记录按键 Seed、读到的 ID 和偏移值。点击 **脚本目录** 即可找到。
