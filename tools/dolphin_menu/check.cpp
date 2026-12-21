#include <QApplication>
#include <QFile>
#include <QMainWindow>
#include <QMenuBar>
#include <QToolBar>
#include <QTemporaryDir>
#include <QTimer>
class RenderWidget : public QWidget {
 Q_OBJECT
};
#include "check.moc"
int main(int argc,char** argv){
    QTemporaryDir folder;
    if(!folder.isValid())return 10;
    qputenv("PRP_SESSION",folder.path().toUtf8());
    qputenv("QT_QPA_GENERIC_PLUGINS","prppilot");
    QApplication app(argc,argv);
    QMainWindow window;
    window.setAttribute(Qt::WA_DontShowOnScreen);
    window.menuBar()->addMenu("Help");
    window.addToolBar("Toolbar")->addAction("Test");
    auto render=new RenderWidget;
    render->setWindowRole("renderer");
    window.setCentralWidget(render);window.resize(1000,722);window.show();
    QTimer::singleShot(850,[&]{
        auto menu=window.findChild<QMenu*>("PilotMenu");
        if(!menu||window.menuBar()->actions().last()!=menu->menuAction())return app.exit(1);
        if(render->width()*3!=render->height()*4)return app.exit(2);
        const bool xd=qEnvironmentVariable("PRP_CODE").startsWith("GXX");
        for(auto key:{"ids","static","party","spot"}){
            auto action=menu->findChild<QAction*>(key);
            if(!xd&&QByteArray(key)=="spot"){if(action)return app.exit(3);continue;}
            if(!action)return app.exit(4);
            action->trigger();
            QFile request(folder.path()+"/menu.request");
            if(!request.open(QIODevice::ReadOnly)||request.readAll()!=key)return app.exit(5);
        }
        window.resize(window.width()-80,window.height());
        QTimer::singleShot(450,[&]{app.exit(render->width()*3==render->height()*4?0:6);});
    });
    return app.exec();
}
