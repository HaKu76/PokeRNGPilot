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
                connect(shot, &QAction::triggered, this, [this,zh] {
                    if (!emuThread->emuIsActive()) return;
                    QImage image(256,384,QImage::Format_RGB32);
                    {
                        QMutexLocker render(&emuInstance->renderLock);
                        auto nds = emuInstance->getNDS();
                        if (!nds) return;
                        QMutexLocker front(&emuThread->frontBufferLock);
                        auto& screens = nds->GPU.Framebuffer[emuThread->frontBuffer];
                        if (!screens[0] || !screens[1]) return;
                        for (int i=0;i<2;i++) memcpy(image.scanLine(i*192),screens[i].get(),256*192*4);
                    }
                    const QString file=qEnvironmentVariable("PRP_SHOT_PATH")+"-"+QDateTime::currentDateTime().toString("yyyyMMdd-HHmmss-zzz")+".png";
                    if (!image.save(file)) QMessageBox::warning(this,zh?"截图失败":"Screenshot failed",file);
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
                auto party = tools->addAction(zh ? "战斗面板" : "Battle panel");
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
                    addPilot(tools, "Seed to Time", "time");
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
                });
                check->start(50);
            }""")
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

# Use the same Windows taskbar group as Pilot and mGBA.
s = '#include <QLibrary>\n' + s.replace('int main(int argc, char** argv)\n{', '''int main(int argc, char** argv)
{
#ifdef Q_OS_WIN
    if (qEnvironmentVariableIsSet("PRP_DS_SESSION")) {
        using SetId = long (__stdcall *)(const wchar_t*);
        auto setId = reinterpret_cast<SetId>(QLibrary::resolve("shell32", "SetCurrentProcessExplicitAppUserModelID"));
        if (setId) setId(L"HaKu76.PokeRNGPilot");
    }
#endif''')
assert "SetCurrentProcessExplicitAppUserModelID" in s
path.write_text(s, "utf8")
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

# Hold the planned DS keys until the game builds its initial PID seed.
path = qt / "EmuThread.cpp"
s = '#include <QFile>\n' + path.read_text('utf8')
s="#include <QSaveFile>\n#include <QDateTime>\n#include <QSharedMemory>\n#include <QCoreApplication>\n#include <QMutexLocker>\n#include <atomic>\n#include <cstddef>\n#include <new>\n"+s
anchor = 'using namespace melonDS;'
assert s.count(anchor)==1
s=s.replace(anchor,anchor+'''

namespace {
struct PilotHistory {
    std::atomic<quint64> latest{}, cursor{}, samples[4096]{}, delays[4096]{}, speedTag{0x49444634}, speed{}, rtcTag{0x52544334}, rtcShift{}, rtcEdge{}, sides{};
    std::atomic<quint64> stepTag{0x43545031}, stepReady{}, stepRequest{};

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
static_assert(sizeof(PilotHistory)==8203*8);
thread_local PilotHistory* pilotHistory=nullptr;
thread_local bool pilotCurrent=false;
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
            const bool ready=emuStatus==emuStatus_Paused && emuPauseStack==1 &&
                emuActive && pilotCurrent && !pilotGuard && msgQueue.empty() &&
                emuInstance->inputMask==0xfff && !emuInstance->isTouching && !emuInstance->hotkeyMask &&
                emuInstance->nds && emuInstance->nds->IsRunning() && !emuInstance->nds->IsLidClosed() &&
                emuInstance->nds->NumFrames==previousFrame && !videoSettingsDirty &&
                !emuInstance->nds->GPU.GetRenderer3D().NeedsShaderCompile();
            pilotStep=pilotHistory->poll(ready,pilotTicks,ready ? quint32(QDateTime::currentMSecsSinceEpoch()) : 0);
            if (pilotStep!=PilotHistory::Idle) emuStatus=emuStatus_FrameStep;
        }

''' + anchor)
anchor='        Message msg = msgQueue.dequeue();'
assert s.count(anchor)==1
s=s.replace(anchor,anchor+'''
        if (pilotHistory) {
            pilotHistory->disarm();
            // A loaded state may have exactly the same NumFrames. Require
            // a fresh native frame before accepting the next Pilot step.
            if (msg.type==msg_EmuReset || msg.type==msg_EmuStop || msg.type==msg_LoadState ||
                msg.type==msg_UndoStateLoad || msg.type==msg_ImportSavefile || msg.type==msg_BootROM ||
                msg.type==msg_BootFirmware || msg.type==msg_InsertCart || msg.type==msg_EjectCart)
                pilotCurrent=false;
        }''')
anchor = 'emuInstance->nds->SetKeyMask(emuInstance->inputMask);'
assert s.count(anchor)==1
s=s.replace(anchor,'''static thread_local unsigned pilotHeld = qEnvironmentVariableIntValue("PRP_BOOT_KEYS") & 4095;
            bool pilotFast = false;
            const bool pilotTouch = !pilotGuard && pilotStep==PilotHistory::Idle && emuInstance->isTouching;
            const unsigned pilotInput = pilotStep==PilotHistory::Confirm ? 0xffeu :
                pilotStep==PilotHistory::Advance ? 0xfffu :
                pilotGuard ? (0xfffu & ~pilotHeld) : emuInstance->inputMask;
            emuInstance->nds->SetKeyMask(pilotInput);''')
s=s.replace('if (emuInstance->isTouching)', 'if (pilotTouch)')
anchor='nlines = emuInstance->nds->RunFrame();'
assert s.count(anchor)==1
s=s.replace(anchor,anchor+'''
                if (pilotStep==PilotHistory::Confirm) emuInstance->nds->SetKeyMask(0xfffu);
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
                            // Expire fast-forward on reload, missing controller or arrival at the braking point.
                            quint64 command=history->speed.load(std::memory_order_acquire);
                            pilotFast=quint16(command>>48)==epoch && quint16(pilotTicks-quint16(command>>32))<120
                                      && delay>0 && delay<quint32(command);
                            if (command && !pilotFast) history->speed.compare_exchange_strong(command,0);
                            history->delays[pilotTicks&4095].store((quint64(pilotTicks&65535)<<48)|
                                (quint64(counter>1?2:counter)<<32)|delay,std::memory_order_release);
                        }
                        history->cursor.store((quint64(0x4454)<<48)|(quint64(epoch)<<32)|pilotTicks,
                                              std::memory_order_release);
                        pilotCurrent=true;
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
