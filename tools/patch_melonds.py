"""Prepare a pinned melonDS tree with a native Pilot menu."""
import hashlib
from pathlib import Path
import tarfile
import urllib.request

root = Path("work")
root.mkdir(exist_ok=True)
archive = root / "nds-full.tgz"
if not archive.exists():
    urllib.request.urlretrieve("https://codeload.github.com/melonDS-emu/melonDS/tar.gz/refs/tags/1.1", archive)
if hashlib.sha256(archive.read_bytes()).hexdigest() != "61e339bcb18a68a17485973637d972ea628c5624d7e6b8adf6870f895d5e26fd":
    raise RuntimeError("Unexpected melonDS source hash")
with tarfile.open(archive) as source:
    source.extractall(root / "ds-menu", members=[f for f in source if f.isfile()])
qt = root / "ds-menu/melonDS-1.1/src/frontend/qt_sdl"
# A hidden main window does not hide modal dialogs. Avoid creating message
# boxes at all in a controller-owned session, including during early startup.
lab = r'''#pragma once
#include <QFile>
#include <QMessageBox>

namespace PilotLab {
inline bool active() {
    static const bool enabled = qgetenv("PRP_NDS_LAB") == "1" &&
                                !qEnvironmentVariable("PRP_DS_SESSION").trimmed().isEmpty();
    return enabled;
}
inline void report(const QString& text) {
    if (!active()) return;
    QFile log(qEnvironmentVariable("PRP_DS_SESSION") + ".error");
    if (log.open(QIODevice::WriteOnly | QIODevice::Append))
        log.write(text.toUtf8() + '\n');
}
'''
# Forward the exact Qt overload in normal sessions. No is the safe reply to
# Yes/No prompts and never approves an Ok/Cancel operation.
for method in ("critical", "warning", "question"):
    lab += f'''template<class... Buttons>
inline auto {method}(QWidget* parent, const QString& title, const QString& text, Buttons... buttons)
    -> decltype(QMessageBox::{method}(parent, title, text, buttons...)) {{
    if (!active()) return QMessageBox::{method}(parent, title, text, buttons...);
    report(title + " - " + text);
    return QMessageBox::No;
}}
'''
(qt / "PilotLab.h").write_text(lab + "}\n", "utf8")
path = qt / "Window.cpp"
s = path.read_text("utf8").replace("#include <QMenuBar>", "#include <QMenuBar>\n#include <QSaveFile>\n#include <QDateTime>\n#include <QImage>")
s = s.replace('QMenuBar * menubar = new QMenuBar();', '''QMenuBar * menubar = new QMenuBar();
        const QString channel = qEnvironmentVariable("PRP_DS_SESSION");
        const bool zh = !channel.isEmpty() && !qEnvironmentVariableIsSet("PRP_EN");
        auto addPilot = [this, channel](QMenu* menu, const QString& text, QByteArray command) {
            connect(menu->addAction(text), &QAction::triggered, this, [channel, command] {
                QSaveFile out(channel);
                if (out.open(QIODevice::WriteOnly) && out.write(command) == command.size())
                    out.commit();
            });
        };
        if (!channel.isEmpty())
            menubar->setStyleSheet("QMenuBar { background: white; spacing: 0; } QMenuBar::item { background: transparent; padding: 4px 5px; color: #202731; } QMenuBar::item:selected { background: #e5ecf3; border-radius: 4px; }");''')
for en, cn in zip("File System View Config Help".split(), "文件 系统 显示 设置 帮助".split()):
    s = s.replace(f'menubar->addMenu("{en}")', f'menubar->addMenu(zh ? "{cn}" : "{en}")')
s = s.replace('actImportSavefile =', '''if (!channel.isEmpty())
                addPilot(menu, zh ? "电池存档" : "Battery save", "save");
            if (!channel.isEmpty()) {
                auto shot = menu->addAction(zh ? "保存截图" : "Save screenshot");
                shot->setObjectName("PilotShot");
                connect(shot, &QAction::triggered, this, [this,zh,channel] {
                    if (!emuThread->emuIsActive()) { PilotLab::report("PilotShot: emulator inactive"); return; }
                    QImage image(256,384,QImage::Format_RGB32);
                    if (image.isNull()) { PilotLab::report("PilotShot: allocation failed"); return; }
                    {
                        QMutexLocker render(&emuInstance->renderLock);
                        auto nds = emuInstance->getNDS();
                        if (!nds) { PilotLab::report("PilotShot: no console"); return; }
                        QMutexLocker front(&emuThread->frontBufferLock);
                        auto& screens = nds->GPU.Framebuffer[emuThread->frontBuffer];
                        if (!screens[0] || !screens[1]) { PilotLab::report("PilotShot: no frame"); return; }
                        for (int i=0;i<2;i++) memcpy(image.scanLine(i*192),screens[i].get(),256*192*4);
                    }
                    QString prefix=qEnvironmentVariable("PRP_SHOT_PATH");
                    if (PilotLab::active() && prefix.isEmpty()) prefix=channel;
                    const QString file=prefix+"-"+QDateTime::currentDateTime().toString("yyyyMMdd-HHmmss-zzz")+".png";
                    if (PilotLab::active()) {
                        // A controller polling for a new PNG must never see a partial image.
                        QSaveFile output(file);
                        if (!output.open(QIODevice::WriteOnly) || !image.save(&output,"PNG") || !output.commit())
                            PilotLab::report("PilotShot: " + file + " - " + output.errorString());
                    } else if (!image.save(file)) QMessageBox::warning(this,zh?"截图失败":"Screenshot failed",file);
                });
            }
            actImportSavefile =''', 1)
marker = 'QMenu * menu = menubar->addMenu(zh ? "帮助" : "Help");'
assert marker in s
s = s.replace(marker, marker + '''
            if (!channel.isEmpty()) {
                auto tools = menubar->addMenu(zh ? "自动驾驶" : "Pilot");
                addPilot(tools, zh ? "TID/SID 乱数" : "TID/SID", "ids");
                addPilot(tools, zh ? "定点乱数" : "Static encounters", "static");
                addPilot(tools, zh ? "野生乱数" : "Wild encounters", "wild");
                addPilot(tools, zh ? "孵蛋乱数" : "Eggs", "egg");
                addPilot(tools, zh ? "捕捉乱数" : "Capture RNG", "capture");
                tools->addSeparator();
                auto party = tools->addAction(zh ? "信息面板" : "Info Panel");
                auto dock = tools->addAction(zh ? "窗口吸附" : "Snap windows");
                party->setCheckable(true);dock->setCheckable(true);
                connect(tools,&QMenu::aboutToShow,this,[=]{
                    QFile f(channel+".prefs");
                    auto flags=f.open(QIODevice::ReadOnly)?f.readAll():QByteArray("01");
                    party->setChecked(flags.startsWith("1"));dock->setChecked(flags.endsWith("1"));
                });
                auto setting=[channel](QAction* item,const QByteArray& name){
                    QObject::connect(item,&QAction::triggered,item,[channel,name](bool on){
                        QSaveFile out(channel);
                        if(out.open(QIODevice::WriteOnly)){out.write(name+(on?"1":"0"));out.commit();}
                    });
                };
                setting(party,"party");setting(dock,"dock");
                if (!qEnvironmentVariableIsSet("PRP_DS5")) {
                    tools->addSeparator();
                    addPilot(tools, zh ? "Seed查询时间" : "Seed to Time", "time");
                }
            }
            ''')
labels = {
    "Open ROM...": "打开 ROM...", "Open recent": "最近打开", "Boot firmware": "启动固件",
    "Insert cart...": "插入卡带...", "Eject cart": "弹出卡带", "Import savefile": "导入存档",
    "Save state": "即时存档", "Load state": "即时读档", "File...": "文件...",
    "Undo state load": "撤销读档", "Open melonDS directory": "打开模拟器目录", "Quit": "退出",
    "Pause": "暂停", "Reset": "重启", "Stop": "停止", "Frame step": "逐帧",
    "Power management": "电源管理", "Date and time": "日期和时间", "Enable cheats": "启用金手指",
    "Setup cheat codes": "金手指设置", "ROM info": "ROM 信息", "RAM search": "内存搜索",
    "Manage DSi titles": "管理 DSi 软件", "Multiplayer": "联机", "Launch new instance": "新建实例",
    "Screen size": "画面大小", "Screen rotation": "画面旋转", "Screen gap": "双屏间距",
    "Screen layout": "双屏布局", "Natural": "默认", "Vertical": "上下排列", "Horizontal": "左右排列",
    "Hybrid": "混合排列", "Swap screens": "交换双屏", "Screen sizing": "双屏比例",
    "Even": "等大", "Emphasize top": "放大上屏", "Emphasize bottom": "放大下屏",
    "Top only": "仅上屏", "Bottom only": "仅下屏", "Auto": "自动",
    "Force integer scaling": "强制整数缩放", "Aspect ratio": "宽高比", "Open new window": "新建窗口",
    "Screen filtering": "画面滤镜", "Show OSD": "显示屏幕提示", "Emu settings": "模拟器设置",
    "Preferences...": "偏好设置...", "Input and hotkeys": "按键设置", "Video settings": "视频设置",
    "Camera settings": "相机设置", "Audio settings": "音频设置", "Multiplayer settings": "联机设置",
    "Wifi settings": "无线网络设置", "Firmware settings": "固件设置", "Interface settings": "界面设置",
    "Path settings": "路径设置", "Savestate settings": "即时存档设置", "Separate savefiles": "独立存档",
    "Limit framerate": "限制帧率", "Audio sync": "音频同步", "About...": "关于...",
}
translations = ",\n".join(f'                {{"{key}", "{value}"}}' for key, value in labels.items())
s = s.replace("setMenuBar(menubar);", """
        if (auto shot = menubar->findChild<QAction*>("PilotShot")) {
            QKeySequence key(qEnvironmentVariable("PRP_SHOT","F12"));
            for (auto action : menubar->findChildren<QAction*>())
                if (action->shortcut()==key) action->setShortcut(QKeySequence("Ctrl+"+key.toString()));
            shot->setShortcut(key);
        }
        if (zh) {
            const QMap<QString, QString> names = {
""" + translations + """
            };
            for (auto action : menubar->findChildren<QAction*>()) {
                const auto name = names.constFind(action->text());
                if (name != names.cend()) action->setText(name.value());
            }
        }
        setMenuBar(menubar);""")
s = '#include <QTimer>\n' + s.replace('actPause->setCheckable(true);', """actPause->setCheckable(true);
            if (!channel.isEmpty()) {
                auto check = new QTimer(this);
                connect(check, &QTimer::timeout, this, [this, channel] {
                    if (QFile::remove(channel+".pause") && actPause->isEnabled() && !actPause->isChecked())
                        actPause->trigger();
                    if (PilotLab::active() && QFile::remove(channel+".shot")) {
                        auto shot = menuBar()->findChild<QAction*>("PilotShot");
                        if (shot && shot->isEnabled()) shot->trigger();
                        else PilotLab::report("PilotShot: action unavailable");
                    }
                    if (PilotLab::active() && QFile::remove(channel+".save8")) {
                        if (actSaveState[8]->isEnabled() && !emuInstance->savestateExists(8))
                            actSaveState[8]->trigger();
                        else PilotLab::report("Slot 8 unavailable or already occupied");
                    }
                    if (PilotLab::active() && QFile::remove(channel+".load8")) {
                        if (actLoadState[8]->isEnabled() && emuInstance->savestateExists(8))
                            actLoadState[8]->trigger();
                        else PilotLab::report("Slot 8 unavailable or missing");
                    }
                });
                check->start(50);
            }""")
# A test controller needs a native window for targeted input, but it must
# never activate or display it, even if the host ignores SW_HIDE.
anchor = '\n    show();'
assert s.count(anchor)==1
s=s.replace(anchor,'''
    if (PilotLab::active()) {
        setAttribute(Qt::WA_ShowWithoutActivating);
        setAttribute(Qt::WA_DontShowOnScreen);
        winId();
    }
    show();''')
path.write_text(s, "utf8")
path = qt / "main.cpp"
s = path.read_text("utf8").replace("void pathInit()\n{", '''void pathInit()
{
    if (qEnvironmentVariableIsSet("PRP_DS_SESSION")) {
        emuDirectory = QDir::currentPath();
        return;
    }''')
assert "PRP_DS_SESSION" in s
path.write_text(s, "utf8")

# Suppress any other top-level widgets, including file and archive selectors.
# Reject modal dialogs on their own event loop so a hidden dialog cannot hang
# a test. The main window still has a native handle for targeted input.
s = '#include <QLibrary>\n#include <QTimer>\n' + s.replace('int main(int argc, char** argv)\n{', '''
class PilotLabWindows final : public QObject {
public:
    using QObject::QObject;
    bool eventFilter(QObject* obj, QEvent* event) override {
        if (event->type()!=QEvent::Polish && event->type()!=QEvent::Show) return false;
        auto widget = qobject_cast<QWidget*>(obj);
        if (!widget || !widget->isWindow()) return false;
        widget->setAttribute(Qt::WA_ShowWithoutActivating);
        widget->setAttribute(Qt::WA_DontShowOnScreen);
        if (event->type()==QEvent::Show) {
            if (auto dialog = qobject_cast<QDialog*>(widget)) {
                PilotLab::report(dialog->windowTitle());
                QTimer::singleShot(0, dialog, &QDialog::reject);
                return true;
            }
        }
        return false;
    }
};

int main(int argc, char** argv)
{
    if (PilotLab::active()) {
        QCoreApplication::setAttribute(Qt::AA_DontUseNativeDialogs);
        SDL_setenv("SDL_AUDIODRIVER", "dummy", 1);
    }
#ifdef Q_OS_WIN
    // Use the same Windows taskbar group as Pilot and mGBA.
    if (qEnvironmentVariableIsSet("PRP_DS_SESSION")) {
        using SetId = long (__stdcall *)(const wchar_t*);
        auto setId = reinterpret_cast<SetId>(QLibrary::resolve("shell32", "SetCurrentProcessExplicitAppUserModelID"));
        if (setId) setId(L"HaKu76.PokeRNGPilot");
    }
#endif''')
assert "SetCurrentProcessExplicitAppUserModelID" in s
anchor = '    MelonApplication melon(argc, argv);'
assert s.count(anchor) == 1
s = s.replace(anchor, anchor + '''
    if (PilotLab::active()) melon.installEventFilter(new PilotLabWindows(&melon));''')
path.write_text(s, "utf8")

# QCommandLineParser::process can display a native Windows error or help box
# before the main window exists, bypassing the application's event filter.
path = qt / "CLI.cpp"
s = path.read_text("utf8")
anchor = "    parser.process(melon);"
assert s.count(anchor) == 1
s = s.replace(anchor, '''    if (PilotLab::active()) {
        if (!parser.parse(melon.arguments())) {
            PilotLab::report(parser.errorText());
            exit(1);
        }
        if (parser.isSet("help") || parser.isSet("help-all")) exit(0);
    } else {
        parser.process(melon);
    }''')
path.write_text('#include "PilotLab.h"\n' + s, "utf8")

# Patch only files from the pinned source, never a previously generated header.
for name in ("main.cpp", "Window.cpp", "CheatsDialog.cpp", "EmuSettingsDialog.cpp",
             "FirmwareSettingsDialog.cpp", "LANDialog.cpp", "PathSettingsDialog.cpp",
             "TitleManagerDialog.cpp", "TitleManagerDialog.h"):
    path = qt / name
    s = path.read_text("utf8")
    assert "QMessageBox::" in s
    for method in ("critical", "warning", "question"):
        s = s.replace(f"QMessageBox::{method}(", f"PilotLab::{method}(")
    path.write_text('#include "PilotLab.h"\n' + s, "utf8")

path = qt / "EmuInstance.cpp"
s = path.read_text("utf8")
anchor = 'QDateTime time = hosttime.addSecs(localCfg.GetInt64("RTC.Offset"));'
assert anchor in s
s = s.replace(anchor, anchor + '''
    const auto target = QDateTime::fromString(qEnvironmentVariable("PRP_BOOT_CLOCK"), Qt::ISODate);
    if (target.isValid()) time = target;''')
path.write_text(s, "utf8")

# Observe Gen 5's plain startup parameters while the game builds them.
core = qt.parent.parent / 'NDS.cpp'
c = core.read_text('utf8')
anchor = 'u32 NDS::RunFrame()\n{\n#ifdef JIT_ENABLED'
assert anchor in c
c = c.replace('namespace melonDS\n{', '''namespace melonDS
{
void (*pilotSample)(const u8*, unsigned) = nullptr;
static unsigned pilotFrames = 0;''',1)
c = c.replace(anchor, '''u32 NDS::RunFrame()
{
    if (pilotSample && ++pilotFrames <= 900)
        pilotSample(MainRAM, MainRAMMask + 1);
#ifdef JIT_ENABLED''')
c = c.replace('ARM9.Execute<cpuMode>();','''ARM9.Execute<cpuMode>();
                    if (pilotSample && pilotFrames <= 900) {
                        const u32 sp = ARM9.R[13];
                        const bool dt = (sp & ~0x3fffu) == ARM9.DTCMBase;
                        if (dt || (sp >> 24) == 2) {
                            const unsigned size = dt ? 16384 : MainRAMMask + 1;
                            const unsigned pos = sp & (size - 1);
                            const unsigned begin = pos > 128 ? pos - 128 : 0;
                            pilotSample((dt ? ARM9.DTCM : MainRAM) + begin,
                                        std::min(size - begin, 1024u));
                        }
                    }''')
assert 'void (*pilotSample)' in c
core.write_text(c,'utf8')
s = '#include <QSaveFile>\n' + s.replace('using namespace melonDS;', '''using namespace melonDS;
namespace melonDS { extern void (*pilotSample)(const u8*, unsigned); }
static QByteArray pilotMac;
static void sampleBoot(const u8* data, unsigned size)
{
    auto mac = reinterpret_cast<const u8*>(pilotMac.constData());
    for (unsigned i=0; i+52<=size; i+=4) {
        const auto p = data+i;
        if (p[26]!=mac[4] || p[27]!=mac[5] || p[29]!=mac[1] || p[30]!=mac[2]) continue;
        if (p[23] || p[24] || p[25] || !p[22] || p[3]!=2 || p[7]!=2 ||
            p[11]!=2 || p[15]!=2 || p[19]!=2 || p[35]>6 || !p[33] || p[33]>0x12 ||
            !p[34] || p[34]>0x31 || p[37]>0x59 || p[38]>0x59 || p[39]) continue;
        const unsigned timer = p[20] | (p[21]<<8);
        if (!timer) continue;
        const unsigned hw = p[22] | ((p[28]^mac[0])<<8) | ((p[31]^mac[3])<<16);
        QSaveFile out(qEnvironmentVariable("PRP_DS_SESSION")+".boot");
        auto record = pilotMac.toHex()+'\\n'+QByteArray::number(timer)+'\\n'+QByteArray::number(hw);
        if (out.open(QIODevice::WriteOnly) && out.write(record)==record.size() && out.commit())
            pilotSample = nullptr;
        return;
    }
}''',1)
anchor = '    firmware.UpdateChecksums();\n}'
assert s.count(anchor)==1
s = s.replace(anchor,'''    if (qEnvironmentVariableIsSet("PRP_DS5") && qEnvironmentVariableIsSet("PRP_DS_SESSION")) {
        auto raw = qgetenv("PRP_DS_MAC").toLower();
        auto custom = QByteArray::fromHex(raw);
        if (custom.size()==6 && custom.toHex()==raw && !(custom.at(0)&1) && custom!=QByteArray(6,0)) {
            memcpy(header.MacAddr.data(), custom.constData(), 6);
            header.UpdateChecksum();
        }
        pilotMac = QByteArray(reinterpret_cast<const char*>(header.MacAddr.data()),6);
        pilotSample = sampleBoot;
        QSaveFile out(qEnvironmentVariable("PRP_DS_SESSION")+".mac");
        if (out.open(QIODevice::WriteOnly) && out.write(pilotMac.toHex())==12) out.commit();
    }
''' + anchor)
path.write_text(s,'utf8')

# Set the subsecond part of a simulated boot clock once, without changing
# the timer frequency, alarm data, game memory or system clock.
path = qt.parents[1] / "RTC.h"
s = path.read_text('utf8')
slot = '    void ClockTimer(u32 param);'
assert s.count(slot)==1
path.write_text(s.replace(slot, slot+'''
    void SetPilotFraction(u32 ticks) {
        ClockCount = (ClockCount & ~0x7fffu) | (ticks & 0x7fff);
    }'''), 'utf8')

# A native load normally mirrors the entire cart's SRAM to disk. These two
# in-memory checkpoints are only valid while that SRAM remains unchanged.
path = qt / "Platform.cpp"
s = path.read_text('utf8')
anchor = 'void WriteNDSSave(const u8* savedata, u32 savelen, u32 writeoffset, u32 writelen, void* userdata)\n{'
assert s.count(anchor)==1
path.write_text(s.replace(anchor,'thread_local bool pilotTransientLoad = false;\n'+anchor+'''
    if (pilotTransientLoad) return;'''),'utf8')

# Hold the planned DS keys until the game builds its initial PID seed.
path = qt / "EmuThread.cpp"
s = '#include <QFile>\n#include <QScopedValueRollback>\n' + path.read_text('utf8')
s="#include <QSaveFile>\n#include <QDateTime>\n#include <QSharedMemory>\n#include <QCoreApplication>\n#include <QMutexLocker>\n#include <atomic>\n#include <cstddef>\n#include <new>\n"+s
anchor = 'using namespace melonDS;'
assert s.count(anchor)==1
s=s.replace(anchor,anchor+'''

namespace melonDS::Platform { extern thread_local bool pilotTransientLoad; }
namespace {
struct PilotHistory {
    std::atomic<quint64> latest{}, cursor{}, samples[4096]{}, delays[4096]{}, speedTag{0x49444634}, speed{}, rtcTag{0x52544334}, rtcShift{}, rtcEdge{}, sides{};
    std::atomic<quint64> stepTag{0x43545031}, stepReady{}, stepRequest{};
    // A single consumer requests an upper-screen snapshot. No continuous copying.
    std::atomic<quint64> upperTag{0x55505031}, upperRequest{}, upperDone{};
    quint32 upper[256*192]{};
    std::atomic<quint64> continueTag{0x43544331}, continueClock{};
    std::atomic<quint64> pairTag{0x50414931};
    quint32 lower[256*192]{};
    // Append-only: older Pilot builds still use the same capture offsets.
    std::atomic<quint64> roamTag{0x524F4131}, roamRequest{}, roamArgs{}, roamReply{}, roamStatus{};
    quint32 roamUpper[256*192]{};
    // Continue: one short-lived input, resolved before RunFrame rather than
    // via the Qt event queue. Older clients leave the request word at zero.
    std::atomic<quint64> menuTag{0x41444c31}, menuState{}, menuRequest{}, menuReply{};
    std::atomic<quint64> arrowTag{0x41525231}, arrowRequest{};

    enum Step { Idle, Advance, Confirm };
    void disarm() {
        stepReady.store(0);
        stepRequest.exchange(0);
    }

    Step poll(bool paused, quint32 ticks, quint32 now) {
        const quint64 published=cursor.load(std::memory_order_acquire);
        if (!paused || (published>>48)!=0x4454 || quint32(published)!=ticks) {
            disarm();
            return Idle;
        }
        // Do not accept a request written before the first paused snapshot
        // or during the preceding step, even when the tick happens to match.
        if (stepReady.load()!=published) {
            stepRequest.exchange(0);
            stepReady.store(published);
            return Idle;
        }
        const quint64 request=stepRequest.exchange(0);
        const quint32 stamp=quint32(request>>32);
        if (!request || quint32(request)!=ticks || ((now-stamp)&0x7fffffffu)>=250)
            return Idle;
        stepReady.store(0);
        return (stamp & 0x80000000u) ? Confirm : Advance;
    }
};
static_assert(std::atomic<quint64>::is_always_lock_free);
static_assert(offsetof(PilotHistory,stepTag)==8200*8);
static_assert(offsetof(PilotHistory,stepReady)==8201*8);
static_assert(offsetof(PilotHistory,stepRequest)==8202*8);
static_assert(offsetof(PilotHistory,upperTag)==8203*8);
static_assert(offsetof(PilotHistory,upper)==8206*8);
static_assert(offsetof(PilotHistory,continueTag)==8206*8+256*192*4);
static_assert(offsetof(PilotHistory,lower)==8209*8+256*192*4);
static_assert(offsetof(PilotHistory,roamTag)==8209*8+256*192*8);
static_assert(offsetof(PilotHistory,roamUpper)==8214*8+256*192*8);
static_assert(offsetof(PilotHistory,menuTag)==8214*8+256*192*12);
thread_local PilotHistory* pilotHistory=nullptr;
thread_local unsigned pilotMenuHold=0, pilotArrowHold=0;
thread_local quint64 pilotArrow=0;
thread_local bool pilotCurrent=false;

// Owned by this emulation thread, never a user Slot or a filename supplied by
// the controller. Keep both screens because melonDS does not serialize them.
struct PilotRoam {
    enum Command { Begin=1, Pause, Resume, SaveIn, SaveOut, LoadIn, LoadOut, Step, Screen, Hit, Restore };
    enum Result { Ok, Unsupported, WrongOwner, Busy, Invalid, Failed, SaveChanged, Stale };
    struct Point {
        Savestate data{8*1024*1024};
        quint32 screens[2][256*192];
    };
    std::unique_ptr<Point> points[2];
    std::vector<u8> sram;
    quint32 owner=0, keys=0, remaining=0;
    quint64 pending=0;
    int first=-1;
    bool wasPaused=false;
    void publish(bool paused) const {
        pilotHistory->roamStatus.store((quint64(owner)<<8) | (paused?1:0) |
              (points[0]?2:0) | (points[1]?4:0),std::memory_order_release);
    }
    void reply(quint64 ticket, Result result, bool paused) {
        publish(paused);
        pilotHistory->roamReply.store((ticket & ~quint64(255)) | result,std::memory_order_release);
    }
    void interrupt(bool paused) {
        auto ticket=pending;
        *this=PilotRoam{};
        if(ticket)reply(ticket,Stale,paused);
        else publish(paused);
    }
};
thread_local PilotRoam pilotRoam;
// One optional outdoor checkpoint after a miss. It never owns the emulator
// and is claimed only by an explicit follow-up to the same transaction.
struct PilotRoamNext {
    std::unique_ptr<PilotRoam::Point> point;
    std::vector<u8> sram;
    quint64 ticket=0;
};
thread_local PilotRoamNext pilotRoamNext;
}
''')
anchor='    while (emuStatus != emuStatus_Exit)'
assert s.count(anchor)==1
s=s.replace(anchor,'''    unsigned pilotTicks=0;
    quint32 previousFrame=0;
    bool pilotGuard=qEnvironmentVariableIsSet("PRP_DS5") && qEnvironmentVariableIsSet("PRP_BOOT_CLOCK") && qEnvironmentVariableIntValue("PRP_SEED_ADDR") > 0;
''' + anchor)
anchor='        if (emuStatus == emuStatus_Running || emuStatus == emuStatus_FrameStep)'
assert s.count(anchor)==1
s=s.replace(anchor,'''        PilotHistory::Step pilotStep=PilotHistory::Idle;
        if (pilotHistory) {
            // Sample input and queued commands first. Never step over a modal
            // pause, a load/reset, manual input or a native frame-step.
            QMutexLocker lock(&msgMutex);
            auto& roam=pilotRoam;
            if (pilotRoamNext.point && (emuInstance->inputMask!=0xfff || emuInstance->isTouching))
                pilotRoamNext=PilotRoamNext{};
            if (roam.owner || pilotHistory->roamRequest.load()) {
                auto* nds=emuInstance->nds;
                const bool paused=emuStatus==emuStatus_Paused;
                const bool idle=emuInstance->inputMask==0xfff && !emuInstance->isTouching && !emuInstance->hotkeyMask;
                const bool accessible=emuActive && !pilotGuard && nds && nds->IsRunning() && !nds->IsLidClosed()
                    && !videoSettingsDirty && !nds->GPU.GetRenderer3D().NeedsShaderCompile()
                    && ((paused && emuPauseStack==1 && prevEmuStatus==emuStatus_Running)
                        || (emuStatus==emuStatus_Running && emuPauseStack==0));
                roam.publish(paused);
                if (roam.pending && (!accessible || !idle || !paused || !msgQueue.empty())) {
                    roam.reply(roam.pending,PilotRoam::Busy,paused);
                    roam.remaining=0;
                    roam.pending=0;
                }
                if (!roam.pending && msgQueue.empty()) {
                    const quint64 request=pilotHistory->roamRequest.exchange(0);
                    if (request) {
                        // The native message handlers wait on this same thread.
                        // Match their single-level pause semantics without a
                        // broadcast, a hotkey, or unwinding a dialog's pause.
                        auto setPaused=[&](bool stop) {
                            if (stop==(emuStatus==emuStatus_Paused)) return;
                            if (stop) {
                                prevEmuStatus=emuStatus;
                                emuPauseStack=1;
                                emuStatus=emuStatus_Paused;
                                emuInstance->audioDisable();
                            } else {
                                emuPauseStack=0;
                                emuStatus=prevEmuStatus;
                                emuInstance->audioEnable();
                            }
                            emit windowEmuPause(stop);
                        };
                        auto process=[&]() -> PilotRoam::Result {
                            using R=PilotRoam;
                            const quint32 owner=(request>>8)&0xffffff;
                            const auto command=quint8(request);
                            if (quint32(QDateTime::currentMSecsSinceEpoch()-(request>>32))>3000)
                                return R::Stale;
                            if (!owner || (command==R::Begin ? roam.owner!=0 : roam.owner!=owner))
                                return R::WrongOwner;
                            if (!accessible) return R::Busy;
                            if (command==R::Begin) {
                                auto* ram=nds->MainRAM;
                                const auto* code=ram+0x3ffe0c;
                                bool supported=qEnvironmentVariableIsSet("PRP_DS5")
                                    ? (!memcmp(code,"IRA",3) || !memcmp(code,"IRB",3) ||
                                       !memcmp(code,"IRD",3) || !memcmp(code,"IRE",3))
                                    : (!memcmp(code,"IPK",3) || !memcmp(code,"IPG",3) || !memcmp(code,"CPU",3));
                                if (!supported || emuInstance->instanceID!=0 ||
                                    nds->GPU.GPU3D.IsRendererAccelerated()) return R::Unsupported;
                                auto& cart=nds->NDSCartSlot;
                                const auto* data=cart.GetSaveMemory();
                                if (!data || cart.GetSaveMemoryLength()!=524288) return R::Unsupported;
                                roam.sram.assign(data,data+cart.GetSaveMemoryLength());
                                if (pilotRoamNext.point &&
                                    pilotHistory->roamArgs.load()==pilotRoamNext.ticket &&
                                    roam.sram==pilotRoamNext.sram)
                                    roam.points[1]=std::move(pilotRoamNext.point);
                                pilotRoamNext=PilotRoamNext{};
                                roam.owner=owner;
                                roam.wasPaused=paused;
                                pilotHistory->disarm();
                                return R::Ok;
                            }
                            if (command==R::Pause || command==R::Resume) {
                                setPaused(command==R::Pause);
                                return R::Ok;
                            }
                            if (command==R::Hit || (command==R::Restore && roam.first<0)) {
                                setPaused(command==R::Hit ? pilotHistory->roamArgs.load()!=1 : roam.wasPaused);
                                roam=R{};
                                return R::Ok;
                            }
                            if (command==R::Step) {
                                if (!paused || !idle) return R::Busy;
                                const auto args=pilotHistory->roamArgs.load();
                                if (quint32(args)>4095 || !(args>>32) || (args>>32)>1200) return R::Invalid;
                                roam.keys=quint32(args);
                                roam.remaining=quint32(args>>32);
                                roam.pending=request;
                                return R::Ok;
                            }
                            auto& gpu=nds->GPU;
                            auto& screens=gpu.Framebuffer[gpu.FrontBuffer];
                            if (!screens[0] || !screens[1] || gpu.GPU3D.IsRendererAccelerated()) return R::Unsupported;
                            if (command==R::Screen) {
                                if (!paused) return R::Busy;
                                memcpy(pilotHistory->roamUpper,screens[0].get(),sizeof(pilotHistory->roamUpper));
                                return R::Ok;
                            }
                            auto& cart=nds->NDSCartSlot;
                            if (cart.GetSaveMemoryLength()!=roam.sram.size() || !cart.GetSaveMemory() ||
                                memcmp(cart.GetSaveMemory(),roam.sram.data(),roam.sram.size()))
                                return R::SaveChanged;
                            if (command==R::SaveIn || command==R::SaveOut) {
                                if (!idle) return R::Busy;
                                const int index=command==R::SaveOut;
                                if (roam.first!=-1 && (!index || index==roam.first)) return R::Invalid;
                                setPaused(true);
                                auto point=std::make_unique<R::Point>();
                                auto& state=point->data;
                                if (state.Error || !nds->DoSavestate(&state) || state.Error) return R::Failed;
                                for(int n=0;n<2;n++)
                                    memcpy(point->screens[n],screens[n].get(),sizeof(point->screens[n]));
                                roam.points[index]=std::move(point);
                                if (roam.first<0) roam.first=index;
                                return R::Ok;
                            }
                            if (command!=R::LoadIn && command!=R::LoadOut && command!=R::Restore) return R::Invalid;
                            const int index=command==R::Restore?roam.first:int(command==R::LoadOut);
                            auto& point=roam.points[index];
                            if (!point) return R::Invalid;
                            setPaused(true);
                            Savestate state(point->data.Buffer(),point->data.Length(),false);
                            QScopedValueRollback<bool> guard(Platform::pilotTransientLoad,true);
                            if (state.Error || !nds->DoSavestate(&state) || state.Error) return R::Failed;
                            {
                                QMutexLocker frameLock(&frontBufferLock);
                                for(int n=0;n<2;n++)
                                    memcpy(screens[n].get(),point->screens[n],sizeof(point->screens[n]));
                            }
                            pilotCurrent=false; // new history epoch on the very next frame
                            pilotHistory->disarm();
                            pilotHistory->upperRequest.store(0);
                            pilotHistory->speed.store(0);
                            if (command==R::Restore) {
                                const quint64 ticket=pilotHistory->roamArgs.load();
                                if (ticket && index==0 && roam.points[1]) {
                                    pilotRoamNext.point=std::move(roam.points[1]);
                                    pilotRoamNext.sram=std::move(roam.sram);
                                    pilotRoamNext.ticket=ticket;
                                }
                                setPaused(roam.wasPaused);
                                roam=R{};
                            }
                            return R::Ok;
                        };
                        auto result=PilotRoam::Failed;
                        try { result=process(); } catch (const std::bad_alloc&) {}
                        if (quint8(request)==PilotRoam::Restore && result!=PilotRoam::Ok &&
                            roam.owner==((request>>8)&0xffffff)) roam=PilotRoam{};
                        if (!roam.pending) roam.reply(request,result,emuStatus==emuStatus_Paused);
                    }
                }
                if (roam.pending) {
                    pilotStep=PilotHistory::Advance;
                    emuStatus=emuStatus_FrameStep;
                }
            }
            const bool ready=!roam.owner && emuStatus==emuStatus_Paused && emuPauseStack==1 &&
                emuActive && pilotCurrent && !pilotGuard && msgQueue.empty() &&
                emuInstance->inputMask==0xfff && !emuInstance->isTouching && !emuInstance->hotkeyMask &&
                emuInstance->nds && emuInstance->nds->IsRunning() && !emuInstance->nds->IsLidClosed() &&
                emuInstance->nds->NumFrames==previousFrame && !videoSettingsDirty &&
                !emuInstance->nds->GPU.GetRenderer3D().NeedsShaderCompile();
            if (!roam.pending)
                pilotStep=pilotHistory->poll(ready,pilotTicks,ready ? quint32(QDateTime::currentMSecsSinceEpoch()) : 0);
            if (pilotStep!=PilotHistory::Idle) emuStatus=emuStatus_FrameStep;
        }

''' + anchor)
anchor='        Message msg = msgQueue.dequeue();'
assert s.count(anchor)==1
s=s.replace(anchor,anchor+'''
        if (pilotHistory) {
            pilotHistory->disarm();
            pilotHistory->menuRequest.store(0);
            pilotMenuHold=pilotArrowHold=0;
            // A loaded state may have exactly the same NumFrames. Require
            // a fresh native frame before accepting the next Pilot step.
            if (msg.type==msg_EmuReset || msg.type==msg_EmuStop || msg.type==msg_LoadState ||
                msg.type==msg_UndoStateLoad || msg.type==msg_ImportSavefile || msg.type==msg_BootROM ||
                msg.type==msg_BootFirmware || msg.type==msg_InsertCart || msg.type==msg_EjectCart) {
                if (pilotRoam.owner) pilotRoam.interrupt(emuStatus==emuStatus_Paused);
                pilotRoamNext=PilotRoamNext{};
                pilotCurrent=false;
            }
        }''')
assert s.count('SDL_Delay(75);')==1
s=s.replace('SDL_Delay(75);','SDL_Delay(pilotRoam.owner ? 4 : 75);')
anchor = 'emuInstance->nds->SetKeyMask(emuInstance->inputMask);'
assert s.count(anchor)==1
s=s.replace(anchor,'''static thread_local unsigned pilotHeld = qEnvironmentVariableIntValue("PRP_BOOT_KEYS") & 4095;
            bool pilotFast = pilotRoam.pending!=0;
            bool pilotTouch = !pilotGuard && pilotStep==PilotHistory::Idle && emuInstance->isTouching;
            unsigned arrowY=0;
            if (pilotHistory) {
                const quint64 tap=pilotHistory->arrowRequest.exchange(0);
                if (tap) { pilotArrow=tap; pilotArrowHold=4; }
                const quint64 arrow=pilotArrowHold?pilotArrow:0;
                if (arrow && pilotCurrent && !pilotGuard && !pilotRoam.owner && !pilotTouch &&
                    pilotStep==PilotHistory::Idle && emuInstance->inputMask==0xfff &&
                    !pilotMenuHold && !pilotHistory->menuRequest.load() &&
                    !qEnvironmentVariableIsSet("PRP_DS5") && emuStatus==emuStatus_Running &&
                    quint16(arrow>>48)==quint16(pilotHistory->cursor.load()>>32) &&
                    quint32(pilotTicks-quint32(arrow>>16))<12 && (quint16(arrow)==1 || quint16(arrow)==2)) {
                    arrowY=quint16(arrow)==1?171:20;
                    pilotTouch=true;
                }
            }
            if (pilotHistory) {
                quint64 request=pilotHistory->menuRequest.load(std::memory_order_acquire);
                if (request) {
                    const quint64 state=pilotHistory->menuState.load();
                    const quint64 head=pilotHistory->cursor.load();
                    const quint64 sample=pilotHistory->delays[pilotTicks&4095].load();
                    const quint32 current=quint32(sample);
                    const quint32 press=quint16(request>>16);
                    const quint32 at=(state>>32)&0x3fffff;
                    quint32 seed=0;
                    if (at>0 && at<=0x3ffffc)
                        memcpy(&seed,emuInstance->nds->MainRAM+at,4);
                    const bool safe=pilotCurrent && !pilotGuard && !pilotRoam.owner && !pilotTouch &&
                        emuStatus==emuStatus_Running && emuInstance->inputMask==0xfff &&
                        !qEnvironmentVariableIsSet("PRP_DS5") && !emuInstance->nds->IsLidClosed() &&
                        quint32(head)==pilotTicks && quint16(head>>32)==quint16(request>>48) &&
                        quint16(pilotTicks-quint16(request>>32))<=20 &&
                        quint16(sample>>48)==quint16(pilotTicks) && current>0 &&
                        ((current&1u) ^ quint16(sample>>32))==(state>>63) && seed==quint32(state);
                    if ((!safe || current>=press) && pilotHistory->menuRequest.compare_exchange_strong(request,0)) {
                        const bool send=safe && current==press;
                        if (send) pilotMenuHold=2;
                        pilotHistory->menuReply.store((request&~quint64(1)) | (send?1:0),std::memory_order_release);
                    }
                }
            }
            const bool menuA=pilotMenuHold!=0;
            if (menuA) --pilotMenuHold;
            const unsigned pilotInput = pilotRoam.pending ? (0xfffu ^ pilotRoam.keys) :
                (pilotStep==PilotHistory::Confirm || menuA) ? 0xffeu :
                pilotStep==PilotHistory::Advance ? 0xfffu :
                pilotGuard ? (0xfffu & ~pilotHeld) : emuInstance->inputMask;
            emuInstance->nds->SetKeyMask(pilotInput);''')
s=s.replace('if (emuInstance->isTouching)', 'if (pilotTouch)')
s=s.replace('TouchScreen(emuInstance->touchX, emuInstance->touchY)', 'TouchScreen(arrowY?236:emuInstance->touchX, arrowY?arrowY:emuInstance->touchY)')
anchor='nlines = emuInstance->nds->RunFrame();'
assert s.count(anchor)==1
s=s.replace(anchor,anchor+'''
                if (pilotStep==PilotHistory::Confirm || menuA || pilotRoam.pending) emuInstance->nds->SetKeyMask(0xfffu);
                static thread_local const int addr = qEnvironmentVariableIntValue("PRP_SEED_ADDR");
                static thread_local const QString logPath = qEnvironmentVariable("PRP_FRAME_LOG");
                ++pilotTicks;
                // The pilot requests a lower-screen sample only during a save sequence.
                static thread_local const QString session=qEnvironmentVariable("PRP_DS_SESSION");
                // Slot zero keeps the legacy snapshot. Publish the history cursor last.
                if (!session.isEmpty()) {
                    static thread_local QSharedMemory block;
                    auto& history=pilotHistory;
                    static thread_local quint16 epoch=0;
                    if (pilotTicks==1) {
                        block.setNativeKey(QStringLiteral("PokeRNGPilot.NDS.%1").arg(QCoreApplication::applicationPid()));
                        if (block.create(sizeof(PilotHistory)))
                            history=new(block.data()) PilotHistory{};
                    }
                    if (history) {
                        static thread_local const bool ds5=qEnvironmentVariableIsSet("PRP_DS5");
                        if (ds5) {
                            // The battle overlay lives in VRAM H. Reject other overlays and
                            // publish both sides in one atomic word, including cleared turns.
                            auto read=[&](unsigned at){return emuInstance->nds->ARM9Read32(at);};
                            quint64 packed=0;
                            if (read(0x06898c1c)==0x434121e0) {
                                const unsigned base=read(0x06898cb4);
                                if (base==0x0689e7c0 || base==0x0689e7e0 || base==0x0689e960) {
                                    // Mixed radix encodes 14 effects in 30 bits per side.
                                    constexpr unsigned limits[]={8,8,5,5,4,5,3,2,1,1,1,4,4,4};
                                    for (unsigned side=0;side<2;++side) {
                                      quint64 step=quint64(1)<<(30*side);
                                      for (unsigned id=0;id<14;++id) {
                                        const quint64 unit=step;
                                        step*=limits[id]+1;
                                        const unsigned at=base+side*0xe0+id*16;
                                        unsigned value=read(at+12);
                                        if (!value || !read(at)) continue;
                                        if (id<6 || id>=9) {
                                            const unsigned condition=read(at+4), elapsed=read(at+8);
                                            const unsigned duration=(condition>>3)&63;
                                            if (value!=1 || (condition&7)!=2 || duration<=elapsed ||
                                                (duration!=limits[id] && !(id<2 && duration==5))) continue;
                                            value=duration-elapsed;
                                        }
                                        if (value<=limits[id]) packed+=value*unit;
                                      }
                                    }
                                }
                            }
                            history->sides.store(packed ? (0x6ULL<<60)|packed : 0);
                        }
                        const quint64 keys=((~pilotInput)&4095)|(pilotTouch?4096:0);
                        const quint32 frame=emuInstance->nds->NumFrames;
                        if (frame!=previousFrame+1 || (!pilotCurrent && pilotTicks>1)) ++epoch;
                        previousFrame=frame;
                        const auto capture=history->upperRequest.exchange(0);
                        if (capture && quint16(capture>>48)==epoch) {
                            auto& gpu=emuInstance->nds->GPU;
                            auto& screens=gpu.Framebuffer[gpu.FrontBuffer];
                            auto pixels=screens[0].get();
                            // Request bit 47 asks for the cursor and the selected
                            // starter from the same emulated frame.
                            const bool pair=(capture & (1ULL<<47))!=0;
                            if (pixels && (!pair || screens[1])) {
                                history->upperDone.store(0,std::memory_order_release);
                                memcpy(history->upper,pixels,sizeof(history->upper));
                                if (pair) memcpy(history->lower,screens[1].get(),sizeof(history->lower));
                                history->upperDone.store(capture,std::memory_order_release);
                            }
                        }
                        const quint64 value=(keys<<32)|frame;
                        history->samples[pilotTicks&4095].store((quint64(pilotTicks&65535)<<48)|value,
                                                               std::memory_order_release);
                        history->latest.store((quint64(0x4453)<<48)|value,std::memory_order_release);
                        // Preserve the legacy cursor and input ring. Publish both samples before the cursor.
                        static thread_local const int delayAddr=qEnvironmentVariableIntValue("PRP_ID_DELAY");
                        static thread_local const int oldDelayAddr=qEnvironmentVariableIntValue("PRP_ID_DELAY_ORIGINAL");
                        const auto idRam=emuInstance->nds->MainRAM;
                        const int offset=oldDelayAddr>0 && (idRam[0x3ffe6c]&15)==12 ? oldDelayAddr : delayAddr;
                        if (offset>0 && offset<=0x3ffff8) {
                            quint32 delay, counter;
                            memcpy(&delay,idRam+offset,4);
                            memcpy(&counter,idRam+offset+4,4);
                            // Publish the emulator second boundary, independent of the game's RTC polling.
                            static thread_local int lastSec=-1;
                            static thread_local quint16 rtcEpoch=0;
                            int yr,mo,day,hr,minu,secNow;
                            emuInstance->nds->RTC.GetDateTime(yr,mo,day,hr,minu,secNow);
                            if (rtcEpoch!=epoch || secNow!=lastSec) {
                                qint64 stamp=QDateTime(QDate(yr,mo,day),QTime(hr,minu,secNow),Qt::UTC).toSecsSinceEpoch()-946684800;
                                bool continuous=rtcEpoch==epoch && lastSec>=0 && secNow==(lastSec+1)%60;
                                history->rtcEdge.store(continuous?(quint64(stamp)<<32)|frame:0,std::memory_order_release);
                                lastSec=secNow;
                                rtcEpoch=epoch;
                            }
                            // One request, bounded to this run and a recent frame. Keep the RTC ticking.
                            const quint64 request=history->rtcShift.exchange(0);
                            if (request && quint16(request>>48)==epoch && quint16(pilotTicks-quint16(request>>32))<120 &&
                                qEnvironmentVariableIsSet("PRP_BOOT_CLOCK") && !qEnvironmentVariableIsSet("PRP_DS5")) {
                                int delta=qint32(request);
                                if (delta>=-5 && delta<=5 && delta!=0) {
                                    auto& rtc=emuInstance->nds->RTC;
                                    int y,m,d,h,mi,sec;
                                    rtc.GetDateTime(y,m,d,h,mi,sec);
                                    QDateTime shifted=QDateTime(QDate(y,m,d),QTime(h,mi,sec),Qt::UTC).addSecs(delta);
                                    const auto date=shifted.date();
                                    const auto time=shifted.time();
                                    if (shifted.isValid() && date.year()>=2000 && date.year()<=2099)
                                        rtc.SetDateTime(date.year(),date.month(),date.day(),time.hour(),time.minute(),time.second());
                                    lastSec=-1;
                                    history->rtcEdge.store(0);
                                }
                            }
                            // Continue only. Resolve the countdown here, on the frame
                            // that consumes the request, including during fast-forward.
                            const quint64 plan=history->continueClock.exchange(0);
                            const quint16 left=quint16(quint16(plan>>32)-delay);
                            if (plan && quint16(plan>>48)==epoch && left>=75 && left<=460 &&
                                qEnvironmentVariableIsSet("PRP_BOOT_CLOCK") && !qEnvironmentVariableIsSet("PRP_DS5")) {
                                // Aim at the middle of the requested second. Delay is
                                // measured in game ticks, independent of host speed.
                                const double elapsed=left/59.8261-0.5;
                                const int seconds=int(elapsed)+1;
                                const int fraction=int((seconds-elapsed)*32768);
                                const auto target=QDateTime::fromSecsSinceEpoch(946684800LL+quint32(plan)-seconds,Qt::UTC);
                                const auto now=QDateTime(QDate(yr,mo,day),QTime(hr,minu,secNow),Qt::UTC);
                                const auto date=target.date();
                                const auto time=target.time();
                                if (now.isValid() && date.year()>=2000 && date.year()<=2099 &&
                                    qAbs(now.secsTo(target))<=5 && fraction>=0 && fraction<32768) {
                                    auto& rtc=emuInstance->nds->RTC;
                                    rtc.SetDateTime(date.year(),date.month(),date.day(),time.hour(),time.minute(),time.second());
                                    rtc.SetPilotFraction(fraction);
                                    lastSec=-1;
                                    history->rtcEdge.store(0);
                                }
                            }
                            // Expire fast-forward on reload, missing controller or arrival at the braking point.
                            quint64 command=history->speed.load(std::memory_order_acquire);
                            pilotFast=pilotFast || (quint16(command>>48)==epoch && quint16(pilotTicks-quint16(command>>32))<120
                                      && delay>0 && delay<quint32(command));
                            if (command && !pilotFast) history->speed.compare_exchange_strong(command,0);
                            history->delays[pilotTicks&4095].store((quint64(pilotTicks&65535)<<48)|
                                (quint64(counter>1?2:counter)<<32)|delay,std::memory_order_release);
                        }
                        history->cursor.store((quint64(0x4454)<<48)|(quint64(epoch)<<32)|pilotTicks,
                                              std::memory_order_release);
                        pilotCurrent=true;
                        if (pilotRoam.pending && !--pilotRoam.remaining) {
                            pilotRoam.reply(pilotRoam.pending,PilotRoam::Ok,true);
                            pilotRoam.pending=0;
                        }
                    }
                }
                if (addr>0 && !session.isEmpty() && pilotTicks%8==0 && QFile::exists(session+".sample")) {
                    auto& gpu=emuInstance->nds->GPU;
                    auto pixels=gpu.Framebuffer[gpu.FrontBuffer][1].get();
                    if (pixels && QFile::remove(session+".sample")) {
                        QSaveFile file(session+".screen");
                        if(file.open(QIODevice::WriteOnly)){
                            file.write(reinterpret_cast<const char*>(pixels),256*192*4);
                            file.commit();
                        }
                    }
                }
                if (addr > 0 && addr <= 0x3ffff8 && (pilotGuard || !logPath.isEmpty())) {
                    const auto ram=emuInstance->nds->MainRAM;
                    quint64 seed=0;
                    memcpy(&seed,ram+addr,8);
                    if (pilotTicks>=900 || (seed && !memcmp(ram+0x3ffe0c,"IR",2))) { pilotGuard=false; pilotHeld=0; }
                    static thread_local quint64 last=0;
                    static thread_local unsigned lastButtons=0, events=0;
                    const unsigned buttons=((~pilotInput)&4095)|(pilotTouch?4096:0);
                    if (!logPath.isEmpty() && events<50000 && (seed!=last || buttons!=lastButtons)) {
                        int delta=-1;
                        if (last && seed) {
                            quint64 probe=last;
                            for(int i=0;i<=1024;i++,probe=probe*0x5d588b656c078965ULL+0x269ec3ULL)
                                if(probe==seed){delta=i;break;}
                        }
                        QFile out(logPath);
                        if(out.open(QIODevice::WriteOnly|QIODevice::Append)){
                            if(!out.size())out.write("frame\\tseed\\tchange\\tkeys\\n");
                            QStringList names;
                            static const char* labels[]={"A","B","Select","Start","Right","Left","Up","Down","R","L","X","Y","Touch"};
                            for(int i=0;i<13;i++)if(buttons&(1u<<i))names<<labels[i];
                            out.write(QString("%1\\t%2\\t%3\\t%4\\n").arg(pilotTicks).arg(seed,16,16,QChar('0'))
                                .arg(delta<0?QString("-"):QString::number(delta)).arg(names.join("+")).toUtf8());
                        }
                        last=seed;lastButtons=buttons;events++;
                    }
                }''')
anchor='bool enablefastforward = emuInstance->hotkeyDown(HK_FastForward) | emuInstance->fastForwardToggled;'
assert s.count(anchor)==1
s=s.replace(anchor,anchor[:-1]+' | pilotFast;')
anchor='if (emuInstance->doAudioSync && !(fastforward || slowmo))'
assert s.count(anchor)==1
# The audio device stays paused. Waiting for its callback can stall for
# 500 ms, and queued audio would otherwise play upon manual resume.
s=s.replace(anchor,'''if (pilotStep!=PilotHistory::Idle)
                emuInstance->nds->SPU.DrainOutput();
            else ''' + anchor)
path.write_text(s,'utf8')
