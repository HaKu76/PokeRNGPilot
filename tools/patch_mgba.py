from pathlib import Path
import sys
p=Path(sys.argv[1])/'src/platform/qt/Window.cpp'
# This is a release tarball nested in Pilot's checkout. Both configure and
# the standalone version-info target must use mGBA's own release version.
version=Path(sys.argv[1])/'version.cmake'
v=version.read_text(encoding='utf-8')
if 'set(SKIP_GIT ON)' not in v:
    assert 'if(GIT AND NOT SKIP_GIT)' in v
    version.write_text('set(SKIP_GIT ON)\n'+v,encoding='utf-8')
s=p.read_text(encoding="utf-8")
s=s.replace("QKeySequence(Qt::Key_Tab)", "QKeySequence(Qt::Key_Space)")
p.write_text(s,encoding="utf-8")
core=p.with_name("CoreController.cpp")
c=core.read_text(encoding="utf-8")
header=core.with_suffix(".h")
h=header.read_text(encoding="utf-8")
if "m_pilotQuiet" not in h:
    assert "bool m_mute;" in h
    header.write_text(h.replace("bool m_mute;", "bool m_mute;\n\tbool m_pilotQuiet = false;"),encoding="utf-8")
if "pilotSearchBoost" in c:
    # Replace the previous bridge when rebuilding an existing work tree.
    a=c.index('    if (qEnvironmentVariableIsSet("PRP_SESSION")) {', c.index("void CoreController::start() {"))
    b=c.index("    }",c.index("timer->start(25);",a))+5
    c=c[:a]+c[b:]
else:
    c=c.replace('#include "CoreController.h"', '#include "CoreController.h"\n#include <QFile>\n#include <QTimer>')
    c=c.replace("void CoreController::updateFastForward() {", """void CoreController::updateFastForward() {
    if (property("pilotSearchBoost").toBool()) {
        setSync(false);
        return;
    }""")
if "if (!m_pilotQuiet && !m_hwaccel)" not in c:
    c=c.replace("void CoreController::finishFrame() {\n\tif (!m_hwaccel)", "void CoreController::finishFrame() {\n\tif (!m_pilotQuiet && !m_hwaccel)")
    c=c.replace('QMetaObject::invokeMethod(this, "frameAvailable");','if (!m_pilotQuiet) QMetaObject::invokeMethod(this, "frameAvailable");')
assert "if (!m_pilotQuiet && !m_hwaccel)" in c
# Silence the final PCM stream per emulator, including samples restored by a state load.
# Keep draining both channels so fast-forward and the audio clock remain independent.
def patch_once(path, marker, before, after):
    text = path.read_text(encoding="utf-8")
    if marker not in text:
        assert text.count(before) == 1, path
        path.write_text(text.replace(before, after), encoding="utf-8")

root = Path(sys.argv[1])
binding = root/"src/core/scripting.c"
decl = "mSCRIPT_DECLARE_STRUCT_VOID_D_METHOD(mCore, reset, 0);"
patch_once(binding, "_pilotPause", decl, """#include <mgba/core/thread.h>
static void _pilotPause(struct mCore* core) {
    struct mCoreThread* thread = mCoreThreadGet();
    if (thread && thread->core == core) mCoreThreadPauseFromThread(thread);
}
mSCRIPT_DECLARE_STRUCT_VOID_METHOD(mCore, pilotPause, _pilotPause, 0);
""" + decl)
method = "mSCRIPT_DEFINE_STRUCT_METHOD(mCore, setKeys)"
patch_once(binding, "STRUCT_METHOD(mCore, pilotPause)", method,
           method + "\n\tmSCRIPT_DEFINE_STRUCT_METHOD(mCore, pilotPause)")
paused = 'QMetaObject::invokeMethod(controller, "paused");'
if "pilot pause refresh" not in c:
    assert c.count(paused)==1
    c=c.replace(paused, """// pilot pause refresh after suppressed fast-forward frames
        if (controller->m_pilotQuiet) {
            if (!controller->m_hwaccel) {
                unsigned w, h;
                context->core->desiredVideoDimensions(context->core, &w, &h);
                QMutexLocker locker(&controller->m_bufferMutex);
                memcpy(controller->m_completeBuffer.data(), controller->m_activeBuffer.constData(), w * h * BYTES_PER_PIXEL);
            }
            QMetaObject::invokeMethod(controller, "frameAvailable");
        }
        """ + paused)
patch_once(root/'include/mgba/core/sync.h', 'pilotSilence', 'bool audioWait;',
           'bool audioWait;\n\tbool pilotSilence;')
patch_once(root/'src/platform/sdl/sdl-audio.c', 'pilotSilence',
           'mCoreSyncConsumeAudio(audioContext->sync);', """if (audioContext->sync->pilotSilence) {
            memset(data, 0, len * audioContext->obtainedSpec.channels * sizeof(short));
        }
        mCoreSyncConsumeAudio(audioContext->sync);""")
patch_once(p.with_name("AudioDevice.cpp"), 'pilotSilence',
           'mCoreSyncConsumeAudio(&m_context->impl->sync);', """if (m_context->impl->sync.pilotSilence) {
        memset(data, 0, available * sizeof(mStereoSample));
    }
    mCoreSyncConsumeAudio(&m_context->impl->sync);""")
bridge="""void CoreController::start() {
    if (qEnvironmentVariableIsSet("PRP_SESSION")) {
        bool pilotRtcOk = false;
        auto epoch = qEnvironmentVariable("PRP_RTC_MS").toLongLong(&pilotRtcOk);
        if (pilotRtcOk) setFakeEpoch(QDateTime::fromMSecsSinceEpoch(epoch));
        auto timer = new QTimer(this);
        const QString dir = qEnvironmentVariable("PRP_SESSION") + "/";
        const QString frame = dir + "frame";
        const QString pending = dir + "tid-pending";
        const QString request = dir + "request";
        const QString muted = dir + "muted";
        QFile::remove(dir + "closed");
        QFile::remove(muted);
        // Only automatic tasks silence the PCM stream. Do not change the
        // user's mute preference, manual fast-forward or non-ID video.
        connect(timer, &QTimer::timeout, this, [this, dir, frame, pending, request, muted]() {
            if (!hasStarted()) return;
            const bool pausedNow = isPaused();
            if (pausedNow != property("pilotPaused").toBool()) {
                QFile pausedFlag(frame + ".paused");
                if (pausedNow) {
                    if (pausedFlag.open(QIODevice::WriteOnly)) setProperty("pilotPaused", true);
                } else if (!pausedFlag.exists() || pausedFlag.remove()) setProperty("pilotPaused", false);
            }
            bool begin = !m_pilotQuiet && QFile::exists(pending);
            int phase = 1;
            bool wildDone = false;
            if (!begin) {
                QFile state(frame);
                if (state.open(QIODevice::ReadOnly)) {
                    auto fields = state.readLine(256).trimmed().split(' ');
                    if (fields.size() != 8) return;
                    phase = fields[5].toInt();
                    wildDone = (phase < 0) && state.readAll().contains("wild-end ");
                } else if (!m_pilotQuiet) return;
            }
            bool quiet = phase == 1 || phase == 5 || phase == 23;
            bool boost = quiet || phase == 3 || phase == 8 || phase == 16 || phase == 25 || phase == 27;
            bool silence = (boost || phase == 6 || phase == 10) && !QFile::exists(dir + "audible");
            if (begin || property("pilotMuted").toBool() != silence ||
                    property("pilotSearchBoost").toBool() != boost || quiet != m_pilotQuiet) {
                Interrupter lock(this);
                if (begin) {
                    if (!QFile::rename(pending, request)) return;
                    QFile::remove(frame);
                }
                auto sync = &m_threadContext.impl->sync;
                mCoreSyncLockAudio(sync);
                sync->pilotSilence = silence;
                mCoreSyncUnlockAudio(sync);
                m_pilotQuiet = quiet;
                setProperty("pilotMuted", silence);
                setProperty("pilotSearchBoost", boost);
                updateFastForward();
            }
            if (wildDone && !property("pilotWildDone").toBool() && !isPaused()) setPaused(true);
            setProperty("pilotWildDone", wildDone);
            int audio = (silence || phase == 2) && isPaused() ? 2 : (silence ? 1 : 0);
            if (audio != property("pilotAudioState").toInt()) {
                if (audio) {
                    QFile flag(muted);
                    if (!flag.open(QIODevice::WriteOnly) || flag.write(audio == 2 ? "2" : "1") != 1) return;
                } else if (QFile::exists(muted) && !QFile::remove(muted)) return;
                setProperty("pilotAudioState", audio);
            }
        });
        connect(this, &CoreController::stopping, timer, [=]() {
            timer->stop();
            QFile::remove(muted);
            QFile::remove(frame);
            QFile::remove(pending);
            QFile::remove(request);
            QFile closed(dir + "closed");
            closed.open(QIODevice::WriteOnly);
        });
        timer->start(25);
    }"""
c=c.replace("void CoreController::start() {",bridge)
core.write_text(c,encoding="utf-8")
main=p.with_name("main.cpp")
entry=main.read_text(encoding="utf-8")
if "SetCurrentProcessExplicitAppUserModelID" not in entry:
    entry=entry.replace("#include <wincon.h>", "#include <wincon.h>\n#include <QLibrary>")
    entry=entry.replace("AttachConsole(ATTACH_PARENT_PROCESS);", """if (qEnvironmentVariableIsSet("PRP_SESSION")) {
        using SetId = HRESULT (WINAPI *)(PCWSTR);
        auto setId = reinterpret_cast<SetId>(QLibrary::resolve("shell32", "SetCurrentProcessExplicitAppUserModelID"));
        if (setId) setId(L"HaKu76.PokeRNGPilot");
    }
    AttachConsole(ATTACH_PARENT_PROCESS);""")
    main.write_text(entry,encoding="utf-8")
s=s.replace('}, "av", tr("F12"));','}, "av", QKeySequence(qEnvironmentVariable("PRP_SHOT", "F12")));')
s=s.replace('QKeySequence("Ctrl+P")', 'QKeySequence(qEnvironmentVariableIsSet("PRP_SESSION") ? "P" : "Ctrl+P")')
s=s.replace('QKeySequence(Qt::Key_Space)', 'QKeySequence(qEnvironmentVariable("PRP_FAST", "Space"))')
s=s.replace('QKeySequence(qEnvironmentVariableIsSet("PRP_SESSION") ? "P" : "Ctrl+P")',
            'QKeySequence(qEnvironmentVariable("PRP_PAUSE", "Ctrl+P"))')
s=s.replace('QKeySequence(qEnvironmentVariable("PRP_FAST", "Space"))','QKeySequence(qEnvironmentVariableIsSet("PRP_FAST") ? qEnvironmentVariableIntValue("PRP_FAST") : int(Qt::Key_Space))')
s=s.replace('QKeySequence(qEnvironmentVariable("PRP_PAUSE", "Ctrl+P"))','(qEnvironmentVariableIsSet("PRP_PAUSE") ? QKeySequence(qEnvironmentVariableIntValue("PRP_PAUSE")) : QKeySequence(Qt::CTRL + Qt::Key_P))')
def tool_menu(s):
    return (s.replace("auto addTool = [this](", 'auto tools = menuBar()->addMenu(QStringLiteral("乱数工具"));\n        auto addTool = [this, tools](')
             .replace("auto action = menuBar()->addAction(title);","auto action = tools->addAction(title);")
             .replace('addTool(QStringLiteral("乱数工具"), "calculator");', '''if (qEnvironmentVariableIsSet("PRP_ID_ENABLED"))
            addTool(QStringLiteral("TID/SID 乱数"), "calculator");
        addTool(QStringLiteral("定点乱数"), "static");'''))
def localize(s):
    s=s.replace("孵蛋乱数", "孵化乱数")
    if '"tracker");' not in s:
        s=s.replace(', "static");', ', "static");\n        addTool(QStringLiteral("Ironmon Tracker"), "tracker");')
    if 'pilotSnap' not in s:
        tracker = 'addTool(QStringLiteral("Ironmon Tracker"), "tracker");'
        s=s.replace(tracker, tracker + """
        tools->addSeparator();
        auto pilotSnap = tools->addAction(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Snap windows") : tr("自动吸附与整组移动"));
        pilotSnap->setCheckable(true);
        const QString detached = qEnvironmentVariable("PRP_SESSION") + "/detached";
        pilotSnap->setChecked(!QFile::exists(detached));
        connect(tools, &QMenu::aboutToShow, pilotSnap, [pilotSnap, detached]() {
            pilotSnap->setChecked(!QFile::exists(detached));
        });
        connect(pilotSnap, &QAction::triggered, this, [detached](bool checked) {
            if (checked) QFile::remove(detached);
            else QFile(detached).open(QIODevice::WriteOnly);
        });""")
    for zh,en in [("乱数工具","RNG Tools"),("TID/SID 乱数","TID/SID"),("定点乱数","Static Encounters")]:
        s=s.replace('QStringLiteral("'+zh+'")','(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("'+en+'") : tr("'+zh+'"))')
    s=s.replace('tr("乱数工具")','tr("自动驾驶")').replace('QStringLiteral("RNG Tools")','QStringLiteral("Autopilot")')
    if 'PRP_AUX_GBA' not in s:
        s=s.replace('        addTool((qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Static Encounters")',
            '        if (!qEnvironmentVariableIsSet("PRP_AUX_GBA"))\n            addTool((qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Static Encounters")')
    if '"wild");' not in s:
        marker='addTool(QStringLiteral("Ironmon Tracker"), "tracker");'
        s=s.replace(marker, """addTool(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Wild encounters") : tr("野生乱数"), "wild");
        addTool(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Eggs") : tr("孵化乱数"), "egg");
        """ + marker)
    if '"pokerus");' not in s:
        marker='addTool(QStringLiteral("Ironmon Tracker"), "tracker");'
        s=s.replace(marker, """addTool(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Capture RNG") : tr("捕捉乱数"), "capture");
        if (qEnvironmentVariableIsSet("PRP_PKRS"))
            addTool(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Pokérus") : tr("宝可病毒"), "pokerus");
        """ + marker)
    return s.replace('addTool(QStringLiteral("Ironmon Tracker"), "tracker");',
                     'addTool(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("Info Panel") : QStringLiteral("信息面板"), "tracker");')
if 'PRP_SESSION' in s:
    p.write_text(localize(tool_menu(s)),encoding='utf-8')
    sys.exit()
s=s.replace('#include "Window.h"','#include "Window.h"\n#include <QFile>\n#include <QTimer>')
key='m_actions.rebuildMenu(menuBar(), this, *m_shortcutController);'
assert key in s
s=s.replace(key,key+'''
    if (qEnvironmentVariableIsSet("PRP_SESSION")) {
        auto addTool = [this](const QString& title, const QString& tool) {
            auto action = menuBar()->addAction(title);
            connect(action, &QAction::triggered, this, [tool]() {
                QFile event(qEnvironmentVariable("PRP_SESSION") + "/" + tool);
                if (event.open(QIODevice::WriteOnly)) event.write("1");
            });
        };
        addTool(QStringLiteral("乱数工具"), "calculator");

    }''')
key='m_controller->start();'
assert s.count(key)==1
s=s.replace(key,'''#ifdef ENABLE_SCRIPTING
    if (qEnvironmentVariableIsSet("PRP_SESSION")) {
        auto controller = m_controller.get();
        connect(controller, &CoreController::started, this, [this, controller]() {
            if (controller != m_controller.get()) return;
            const QString folder = qEnvironmentVariable("PRP_SESSION");
            QFile handle(folder + "/window");
            if (handle.open(QIODevice::WriteOnly)) handle.write(QByteArray::number(qulonglong(winId())));
            if (!m_scripting) m_scripting = std::make_unique<ScriptingController>();
            m_scripting->setController(m_controller);
            if (!m_scripting->loadFile(folder + "/Pilot.lua")) {
                QFile failure(folder + "/error");
                failure.open(QIODevice::WriteOnly);
            }
        }, Qt::QueuedConnection);
    }
#endif
    '''+key)
p.write_text(localize(tool_menu(s)),encoding='utf-8')
