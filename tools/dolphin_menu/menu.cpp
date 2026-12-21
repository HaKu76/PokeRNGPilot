#include <QApplication>
#include <QFile>
#include <QGenericPlugin>
#include <QMainWindow>
#include <QMenuBar>
#include <QSaveFile>
#include <QScreen>
#include <QTimer>

class PilotSession final : public QObject {
    const QString folder=qEnvironmentVariable("PRP_SESSION");
    const bool xd=qEnvironmentVariable("PRP_CODE").startsWith("GXX");
    const bool en=qEnvironmentVariableIsSet("PRP_EN");
    QTimer scan;
    QSize previous;
    void send(const QByteArray& command){
        QSaveFile file(folder+"/menu.request");
        if(file.open(QIODevice::WriteOnly)&&file.write(command)==command.size())file.commit();
    }
    void install(QMainWindow* window,QWidget* render){
        auto menu=window->menuBar()->addMenu(en?"Autopilot":"自动驾驶");
        menu->setObjectName("PilotMenu");
        auto action=[this,menu](QString title,QByteArray key){
            auto item=menu->addAction(title);
            item->setObjectName(QString::fromLatin1(key));
            connect(item,&QAction::triggered,this,[this,key]{send(key);});
            return item;
        };
        action(en?"Trainer IDs":"表里 ID 乱数","ids");
        action(en?"Static encounters":"定点乱数","static");
        if(xd)action("Poké Spot","spot");
        menu->addSeparator();
        auto party=action(en?"Battle panel":"战斗面板","party");
        party->setCheckable(true);
        connect(menu,&QMenu::aboutToShow,this,[this,party]{
            party->setChecked(QFile::exists(folder+"/party.visible"));
        });
        auto fit=menu->addAction(en?"Fit window to game (4:3)":"窗口适配画面（4∶3）");
        fit->setCheckable(true);fit->setChecked(true);
        auto timer=new QTimer(render);
        timer->setSingleShot(true);
        timer->setInterval(145);
        connect(timer,&QTimer::timeout,fit,[this,window,render,fit]{
            if(!fit->isChecked()||!render->isVisible()||window->isMaximized()||
               window->isFullScreen()||window->isMinimized()||!window->screen())return;
            const QSize chrome=window->size()-render->size();
            const QSize frame=window->frameGeometry().size()-window->size();
            const QSize available=window->screen()->availableGeometry().size()-chrome-frame;
            const bool widthOnly=previous.isValid()&&previous.height()==render->height();
            int units=widthOnly?qRound(render->width()/4.):qRound(render->height()/3.);
            units=qMin(units,qMin(available.width()/4,available.height()/3));
            if(units<=0)return;
            previous=QSize(4*units,3*units);
            if(render->size()!=previous)window->resize(previous+chrome);
        });
        connect(fit,&QAction::toggled,timer,[timer](bool on){if(on)timer->start();});
        timer->setObjectName("PilotFit");render->installEventFilter(this);
        timer->start();
    }
    bool eventFilter(QObject* obj,QEvent* event) override{
        if(event->type()==QEvent::Resize||event->type()==QEvent::Show)
            if(auto timer=obj->findChild<QTimer*>("PilotFit"))timer->start();
        return false;
    }
public:
    PilotSession(){
        connect(&scan,&QTimer::timeout,this,[this]{
            for(auto widget:QApplication::topLevelWidgets()){
                auto window=qobject_cast<QMainWindow*>(widget);
                if(!window||!window->isVisible()||!window->menuWidget())continue;
                for(auto render:window->findChildren<QWidget*>()){
                    if(!render->inherits("RenderWidget")||!render->isVisible()||render->window()!=window)continue;
                    install(window,render);scan.stop();return;
                }
            }
        });
        scan.start(150);
    }
};
class PilotPlugin final : public QGenericPlugin {
    Q_OBJECT
    Q_PLUGIN_METADATA(IID QGenericPluginFactoryInterface_iid FILE "pilot.json")
public:
    QObject* create(const QString& name,const QString&) override{
        if(name.compare("prppilot",Qt::CaseInsensitive)||qEnvironmentVariableIsEmpty("PRP_SESSION"))return nullptr;
        return new PilotSession;
    }
};
#include "menu.moc"
