#include <QApplication>
#include <QFile>
#include <QGenericPlugin>
#include <QMainWindow>
#include <QMenuBar>
#include <QSaveFile>
#include <QScreen>
#include <QThread>
#include <QTimer>
#include <QComboBox>
#include <QDialog>
#include <QPointer>
#include <QFileInfo>
#include <QDateTime>
#include <windows.h>
#include <shobjidl.h>

class PilotSession final : public QObject {
    const QString folder=qEnvironmentVariable("PRP_SESSION");
    const bool xd=qEnvironmentVariable("PRP_CODE").startsWith("GXX");
    const bool en=qEnvironmentVariableIsSet("PRP_EN");
    QTimer scan;
    QSize previous;
    QTimer speed;
    // Real96 exposes no speed setter to Lua. Use the same General pane
    // as the user and restore its exact previous selection on exit.
    QPointer<QMainWindow> host;
    int saved=-1;
    bool changing=false;
    void limit(QMainWindow* window){
        for(auto action:window->findChildren<QAction*>()){
            if(action->text()!=QCoreApplication::translate("MenuBar","Co&nfiguration") &&
               action->text()!="程序设置(&N)" && action->text()!="Co&nfiguration")continue;
            if(!action->isEnabled())return;
            changing=true;
            qApp->installEventFilter(this);
            action->trigger();
            qApp->removeEventFilter(this);
            changing=false;
            return;
        }
    }
    void configure(QDialog* dialog){
        for(auto pane:dialog->findChildren<QWidget*>()){
            if(!pane->inherits("GeneralPane"))continue;
            if(dialog->property("pilotChanging").toBool())return;
            dialog->setProperty("pilotChanging",true);
            dialog->setAttribute(Qt::WA_DontShowOnScreen);
            QTimer::singleShot(0,dialog,[this,dialog,pane]{
                for(auto box:pane->findChildren<QComboBox*>()){
                    if(box->count()<11||!box->itemText(10).contains("100%"))continue;
                    int index=saved<0?0:saved;
                    saved=saved<0?box->currentIndex():-1;
                    box->setCurrentIndex(index);
                    break;
                }
                dialog->accept();
                dialog->setAttribute(Qt::WA_DontShowOnScreen,false);
                dialog->setProperty("pilotChanging",false);
            });
            return;
        }
    }
    void send(const QByteArray& command){
        QSaveFile file(folder+"/menu.request");
        if(file.open(QIODevice::WriteOnly)&&file.write(command)==command.size())file.commit();
    }
    void install(QMainWindow* window,QWidget* render){
        const bool ctr=!render;
        auto bar=window->menuBar();
        auto menu=new QMenu(en?"Autopilot":"自动驾驶",bar);
        if(ctr&&!bar->actions().isEmpty())bar->insertMenu(bar->actions().last(),menu);
        else bar->addMenu(menu);
        populate(menu,ctr);
        if(ctr){
            auto pause=window->findChild<QAction*>("action_Pause");
            auto step=window->findChild<QAction*>("action_Advance_Frame");
            if(!pause||!step)return;
            auto control=new QTimer(window);
            connect(control,&QTimer::timeout,this,[this,pause,step]{
                QFile request(folder+"/frame.request");
                if(!request.open(QIODevice::ReadOnly))return;
                auto cmd=request.read(64).trimmed().split(' ');
                request.close();
                if(!request.remove()||cmd.size()!=2)return;
                auto op=cmd[1];
                bool ok=pause->isEnabled()&&!QApplication::activeModalWidget();
                if(ok){
                    if(op=="pause"||op=="resume"){
                        if(step->isEnabled()!=(op=="pause"))pause->trigger();
                    }else if(op=="step"&&step->isEnabled())step->trigger();
                    else if(op!="status")ok=false;
                }
                // Dispatch acknowledgement only. Verify game state via RPC.
                const auto ack=cmd[0]+(ok?(step->isEnabled()?" paused":" running"):" rejected");
                // Windows may briefly deny replacement while a reader holds the
                // previous reply. Retry only the acknowledgement, never the action.
                for(int attempt=0;attempt<=3;++attempt){
                    if(attempt)QThread::msleep(2);
                    QSaveFile reply(folder+"/frame.reply");
                    if(reply.open(QIODevice::WriteOnly)&&reply.write(ack)==ack.size()&&reply.commit())break;
                }
            });
            control->start(16);
            return;
        }
        host=window;
        window->installEventFilter(this);
        connect(&speed,&QTimer::timeout,render,[this,window,render]{
            if(changing||QApplication::activeModalWidget()||QApplication::activePopupWidget())return;
            QFile file(folder+"/frame");
            bool want=false;
            if(render->isVisible() && file.open(QIODevice::ReadOnly)
               && QFileInfo(file).lastModified().msecsTo(QDateTime::currentDateTime())<500){
                auto fields=file.readLine().simplified().split(' ');
                if(fields.size()<6)return; // Lua is rewriting the snapshot.
                const bool dialogue=fields[4]=="10";
                const bool advancing=fields[4]=="3" && fields[5].toUInt()>(saved>=0?600:1200);
                want=dialogue || advancing;
            }
            if(want!=(saved>=0))limit(window);
        });
        speed.start(100);
        installFit(window,render);
    }
    void populate(QMenu* menu,bool ctr){
        menu->setObjectName("PilotMenu");
        auto action=[this,menu](QString title,QByteArray key){
            auto item=menu->addAction(title);
            item->setObjectName(QString::fromLatin1(key));
            connect(item,&QAction::triggered,this,[this,key]{send(key);});
            return item;
        };
        if(ctr){
            if(qEnvironmentVariableIsSet("PRP_CTR_STATIC"))action(en?"Static encounters":"定点乱数","static");
            if(qEnvironmentVariableIsSet("PRP_TIMEFINDER"))action("3DSTimeFinder","timefinder");
            if(!menu->isEmpty())menu->addSeparator();
        }else{
            action(en?"TID/SID":"TID/SID 乱数","ids");
            action(en?"Static encounters":"定点乱数","static");
            if(qEnvironmentVariable("PRP_CODE")=="GC6J"||qEnvironmentVariable("PRP_CODE")=="GC6E")action(en?"Capture RNG":"捕捉乱数","capture");
            if(xd)action("Poké Spot","spot");
            menu->addSeparator();
        }
        auto party=action(en?"Info Panel":"信息面板","party");
        party->setCheckable(true);
        connect(menu,&QMenu::aboutToShow,this,[this,party]{
            party->setChecked(QFile::exists(folder+"/party.visible"));
        });
    }
    void installFit(QMainWindow* window,QWidget* render){
        auto menu=window->findChild<QMenu*>("PilotMenu");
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
        if(!changing && saved>=0 && host && ((obj==host && event->type()==QEvent::Close) ||
           (obj->inherits("RenderWidget") && event->type()==QEvent::Hide)))limit(host);
        if(changing && event->type()==QEvent::Show)if(auto dialog=qobject_cast<QDialog*>(obj))configure(dialog);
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
                if(qEnvironmentVariableIsSet("PRP_AZAHAR")){
                    if(!window->inherits("GMainWindow"))continue;
                    install(window,nullptr);scan.stop();return;
                }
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
        SetCurrentProcessExplicitAppUserModelID(L"HaKu76.PokeRNGPilot");
        return new PilotSession;
    }
};
#include "menu.moc"
