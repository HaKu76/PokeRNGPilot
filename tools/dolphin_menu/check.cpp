#include <QApplication>
#include <QFile>
#include <QMainWindow>
#include <QMenuBar>
#include <QToolBar>
#include <QTemporaryDir>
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
        host.show();
        QTimer::singleShot(450,[&]{
            auto menu=host.findChild<QMenu*>("PilotMenu");
            if(!menu||host.menuBar()->actions().at(1)!=menu->menuAction())return app.exit(11);
            if(menu->title()!=(qEnvironmentVariableIsSet("PRP_EN")?"Autopilot":"自动驾驶"))return app.exit(12);
            if(menu->actions().size()!=(qEnvironmentVariableIsSet("PRP_TIMEFINDER")?3:1))return app.exit(13);
            for(auto item:menu->actions()){
                if(item->isSeparator())continue;
                item->trigger();
                QFile result(folder.path()+"/menu.request");
                if(!result.open(QIODevice::ReadOnly)||result.readAll()!=item->objectName().toUtf8())return app.exit(14);
            }
            app.exit(0);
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
