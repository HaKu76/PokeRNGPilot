from pathlib import Path
import sys
p=Path(sys.argv[1])/'src/platform/qt/Window.cpp'
s=p.read_text(encoding="utf-8")
s=s.replace("QKeySequence(Qt::Key_Tab)", "QKeySequence(Qt::Key_Space)")
p.write_text(s,encoding="utf-8")
core=p.with_name("CoreController.cpp")
c=core.read_text(encoding="utf-8")
if "pilotSearchBoost" in c and "phase == 8" not in c:
    core.write_text(c.replace("phase == 5 ||","phase == 5 || phase == 8 ||"),encoding="utf-8")
if "pilotSearchBoost" not in c:
    c=c.replace('#include "CoreController.h"', '#include "CoreController.h"\n#include <QFile>\n#include <QTimer>')
    c=c.replace("void CoreController::start() {", """void CoreController::start() {
    if (qEnvironmentVariableIsSet("PRP_SESSION")) {
        auto timer = new QTimer(this);
        const QString file = qEnvironmentVariable("PRP_SESSION") + "/frame";
        connect(timer, &QTimer::timeout, this, [this, file]() {
            if (!hasStarted()) return;
            QFile state(file);
            if (!state.open(QIODevice::ReadOnly)) return;
            auto fields = state.readLine(256).trimmed().split(' ');
            if (fields.size() != 8) return;
            const int phase = fields[5].toInt();
            const bool boost = (phase == 1 || phase == 5 || phase == 8 || (phase == 3 && fields[7].toInt() > 0));
            if (boost == property("pilotSearchBoost").toBool()) return;
            setProperty("pilotSearchBoost", boost);
            updateFastForward();
        });
        connect(this, &CoreController::stopping, timer, &QTimer::stop);
        timer->start(25);
    }""")
    c=c.replace("void CoreController::updateFastForward() {", """void CoreController::updateFastForward() {
    if (property("pilotSearchBoost").toBool()) {
        setSync(false);
        return;
    }""")
    core.write_text(c,encoding='utf-8')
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
def tool_menu(s):
    return (s.replace("auto addTool = [this](", 'auto tools = menuBar()->addMenu(QStringLiteral("乱数工具"));\n        auto addTool = [this, tools](')
             .replace("auto action = menuBar()->addAction(title);","auto action = tools->addAction(title);")
             .replace('addTool(QStringLiteral("乱数工具"), "calculator");', '''if (qEnvironmentVariableIsSet("PRP_ID_ENABLED"))
            addTool(QStringLiteral("表里 ID 乱数"), "calculator");
        addTool(QStringLiteral("定点乱数"), "static");'''))
def localize(s):
    for zh,en in [("乱数工具","RNG Tools"),("表里 ID 乱数","Trainer IDs"),("定点乱数","Static Encounters")]:
        s=s.replace('QStringLiteral("'+zh+'")','(qEnvironmentVariableIsSet("PRP_EN") ? QStringLiteral("'+en+'") : tr("'+zh+'"))')
    return s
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
