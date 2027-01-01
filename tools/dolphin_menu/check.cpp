#include <QApplication>
#include <QDir>
#include <QElapsedTimer>
#include <QFile>
#include <QMainWindow>
#include <QMenuBar>
#include <QToolBar>
#include <QTemporaryDir>
#include <QThread>
#include <QTimer>
class GMainWindow : public QMainWindow {
 Q_OBJECT
};
class RenderWidget : public QWidget {
 Q_OBJECT
};
#include <QDialog>
#include <QComboBox>
class GeneralPane : public QWidget {
 Q_OBJECT
public:
 using QWidget::QWidget;
};
#include "check.moc"
int main(int argc,char** argv){
    QTemporaryDir folder;
    if(!folder.isValid())return 10;
    qputenv("PRP_SESSION",folder.path().toUtf8());
    qputenv("QT_QPA_GENERIC_PLUGINS","prppilot");
    QApplication app(argc,argv);
    if(qEnvironmentVariableIsSet("PRP_AZAHAR")){
        GMainWindow host;
        host.setAttribute(Qt::WA_DontShowOnScreen);
        host.menuBar()->addMenu("Tools");
        host.menuBar()->addMenu("Help");
        QAction pause(&host),step(&host);
        pause.setObjectName("action_Pause");
        step.setObjectName("action_Advance_Frame");
        step.setEnabled(false);
        int steps=0;
        QObject::connect(&pause,&QAction::triggered,[&]{step.setEnabled(!step.isEnabled());});
        QObject::connect(&step,&QAction::triggered,[&]{++steps;});
        host.show();
        QTimer::singleShot(450,[&]{
            auto menu=host.findChild<QMenu*>("PilotMenu");
            if(!menu||host.menuBar()->actions().size()!=3||host.menuBar()->actions().at(1)!=menu->menuAction())return app.exit(11);
            bool en=qEnvironmentVariableIsSet("PRP_EN");
            if(menu->title()!=(en?"Autopilot":"自动驾驶"))return app.exit(12);
            QStringList expected;
            if(qEnvironmentVariableIsSet("PRP_CTR_STATIC"))expected<<"static";
            if(qEnvironmentVariableIsSet("PRP_TIMEFINDER"))expected<<"timefinder";
            if(!expected.isEmpty())expected<<"separator";
            expected<<"party";
            for(auto item:menu->actions()){
                if(expected.isEmpty()||expected.takeFirst()!=(item->isSeparator()?"separator":item->objectName()))return app.exit(13);
                if(item->isSeparator())continue;
                if(item->objectName()=="static"&&item->text()!=(en?"Static encounters":"定点乱数"))return app.exit(15);
                item->trigger();
                QFile result(folder.path()+"/menu.request");
                if(!result.open(QIODevice::ReadOnly)||result.readAll()!=item->objectName().toUtf8())return app.exit(14);
            }
            if(!expected.isEmpty())return app.exit(13);
            struct Command { QByteArray op,state; int steps; };
            const Command commands[]={
                {"status","running",0},{"step","rejected",0},{"pause","paused",0},
                {"pause","paused",0},{"step","paused",1},{"step","",2},
                {"status","paused",2},{"resume","running",2}
            };
            int nonce=0;
            for(const auto& command:commands){
                QByteArray token=QByteArray::number(++nonce);
                QFile result(folder.path()+"/frame.reply");
                // Block one acknowledgement. Retrying the step would advance twice.
                bool blocked=command.state.isEmpty();
                if(blocked&&(!result.remove()||!QDir().mkdir(result.fileName())))return app.exit(19);
                QFile request(folder.path()+"/frame.request");
                auto line=token+" "+command.op;
                if(!request.open(QIODevice::WriteOnly)||request.write(line)!=line.size())return app.exit(16);
                request.close();
                auto expectedReply=token+" "+command.state;
                QElapsedTimer timer;
                timer.start();
                while(timer.elapsed()<1500){
                    QCoreApplication::processEvents(QEventLoop::AllEvents,10);
                    if(blocked){
                        if(!request.exists())break;
                    }else if(result.open(QIODevice::ReadOnly)){
                        auto reply=result.readAll();
                        result.close();
                        if(reply==expectedReply)break;
                    }
                    QThread::msleep(5);
                }
                if(timer.elapsed()>=1500){
                    qWarning()<<"No acknowledgement for"<<command.op<<expectedReply<<request.exists();
                    if(result.open(QIODevice::ReadOnly))qWarning()<<result.readAll();
                    return app.exit(17);
                }
                if(blocked&&!QDir().rmdir(result.fileName()))return app.exit(19);
                if(steps!=command.steps)return app.exit(18);
            }
            app.exit(step.isEnabled()?18:0);
        });
        return app.exec();
    }
    QMainWindow window;
    window.setAttribute(Qt::WA_DontShowOnScreen);
    window.menuBar()->addMenu("Help");
    window.addToolBar("Toolbar")->addAction("Test");
    QDialog dialog(&window);
    GeneralPane pane(&dialog);
    QComboBox speed(&pane);
    for(int i=0;i<=15;i++)speed.addItem(QString::number(i*10)+"%");
    speed.setCurrentIndex(12);
    auto config=window.menuBar()->addAction("Co&nfiguration");
    QObject::connect(config,&QAction::triggered,&dialog,[&]{dialog.exec();});
    auto snapshot=[&](int phase){
        QFile file(folder.path()+"/frame");
        if(file.open(QIODevice::WriteOnly))file.write("0 0 0 GC6J "+QByteArray::number(phase)+" 0\n");
    };
    auto render=new RenderWidget;
    render->setWindowRole("renderer");
    window.setCentralWidget(render);window.resize(1000,722);window.show();
    QTimer::singleShot(850,[&]{
        auto menu=window.findChild<QMenu*>("PilotMenu");
        if(!menu||window.menuBar()->actions().last()!=menu->menuAction())return app.exit(1);
        if(render->width()*3!=render->height()*4)return app.exit(2);
        const bool xd=qEnvironmentVariable("PRP_CODE").startsWith("GXX");
        for(auto key:{"ids","static","party","spot","capture"}){
            auto action=menu->findChild<QAction*>(key);
            if(QByteArray(key)=="capture"&&qEnvironmentVariable("PRP_CODE")!="GC6J"&&qEnvironmentVariable("PRP_CODE")!="GC6E"){if(action)return app.exit(9);continue;}
            if(!xd&&QByteArray(key)=="spot"){if(action)return app.exit(3);continue;}
            if(!action)return app.exit(4);
            action->trigger();
            QFile request(folder.path()+"/menu.request");
            if(!request.open(QIODevice::ReadOnly)||request.readAll()!=key)return app.exit(5);
        }
        window.resize(window.width()-80,window.height());
        snapshot(10);
        QTimer::singleShot(350,[&]{
            if(speed.currentIndex()!=0)return app.exit(7);
            snapshot(11);
            QTimer::singleShot(350,[&]{
                if(speed.currentIndex()!=12)return app.exit(8);
                app.exit(render->width()*3==render->height()*4?0:6);
            });
        });
    });
    return app.exec();
}
