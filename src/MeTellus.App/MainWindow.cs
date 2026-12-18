using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using MeTellus.Core;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Xml;
namespace MeTellus.App;
public sealed class MainWindow:Window
{
    LocalSettings settings=new();
    Workspace? workspace;
    Configuration? config;
    RequestDefinition? current;
    Actor? actor;
    CancellationTokenSource? cancellation;
    bool loading;
    readonly ComboBox env=new(),type=new(),actors=new(),theme=new(),roots=new();
    readonly ListBox requests=new();
    readonly TextBox root=new(),certs=new(),method=new(),url=new(),headers=new(){AcceptsReturn=true,MinHeight=80},schema=new(){Width=210,Watermark="Relativ XSD-sökväg"},status=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap},name=new();
    readonly TextBox seed=new(){Watermark="Seed (valfritt)",Width=115};
    readonly TextBox password=new(){PasswordChar='●',Watermark="Certifikatlösenord (vid behov)"};
    readonly CheckBox remember=new(){Content="Spara lösenord lokalt (Windows)",IsEnabled=OperatingSystem.IsWindows()},bodyEnabled=new(){Content="Skicka body"},negative=new(){Content="Tillåt ogiltig XML (negativt test)"};
    readonly TextEditor template=Editor(),body=Editor(),response=Editor(true),configuration=Editor();
    readonly TextBox responseHeaders=new(){IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap};
    readonly Button send=new(){Content="Skicka",MinWidth=104},cancel=new(){Content="Avbryt",IsEnabled=false};
    readonly TextBlock actorInfo=new(){TextWrapping=TextWrapping.Wrap},result=new(){FontWeight=FontWeight.Bold},contextInfo=new();
    static TextEditor Editor(bool readOnly=false)=>new(){ShowLineNumbers=true,IsReadOnly=readOnly,FontFamily=new FontFamily("monospace"),FontSize=14,SyntaxHighlighting=HighlightingManager.Instance.GetDefinition("XML"),HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,MinHeight=80};
    public MainWindow(bool loadWorkspace=true)
    {
        Title="MeTellus – API-verktyg"; Width=1440;Height=920;MinWidth=950;MinHeight=650;
        try{if(loadWorkspace)settings=LocalSettings.Load();}catch(Exception e){Message("Lokala inställningar: "+e.Message);}
        theme.ItemsSource=new[]{"System","Ljust","Mörkt"};theme.SelectedItem=settings.Theme;
        theme.SelectionChanged+=(_,_)=>Guard(()=>{settings.Theme=(string?)theme.SelectedItem??"System";ApplyTheme();settings.Save();});
        ApplyTheme();
        root.Text=string.IsNullOrEmpty(settings.Root)?Path.Combine(AppContext.BaseDirectory,"examples"):settings.Root;
        certs.Text=string.IsNullOrEmpty(settings.Certificates)?Path.Combine(root.Text!,"certificates"):settings.Certificates;
        env.SelectionChanged+=(_,_)=>Guard(()=>{if(!loading)RefreshAddress();});
        type.SelectionChanged+=(_,_)=>Guard(()=>{if(!loading)RefreshActors();});
        actors.SelectionChanged+=(_,_)=>Guard(()=>{if(!loading){ChooseActor();if(!string.IsNullOrWhiteSpace(template.Text)){body.Text="";Generate();}}});
        requests.SelectionChanged+=(_,_)=>Guard(()=>{if(!loading)SelectRequest();});
        send.Click+=async(_,_)=>await Send();cancel.Click+=(_,_)=>cancellation?.Cancel();
        var top=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),Margin=new Thickness(16,12)};
        var brand=new StackPanel{Spacing=3,Children={new TextBlock{Text="MeTellus",FontSize=25,FontWeight=FontWeight.Bold},contextInfo}};
        top.Children.Add(brand);Grid.SetColumn(theme,1);top.Children.Add(theme);
        var settingsPanel=new StackPanel{Spacing=8,Margin=new Thickness(12),Children={
            Label("Anropskatalog"),WithButton(root,"Välj…",async()=>await Browse(root)),Label("Certifikatkatalog"),WithButton(certs,"Välj…",async()=>await Browse(certs)),
            Row(Button("Läs in arbetsyta",()=>LoadWorkspace()),Button("Öppna exempel",()=>{root.Text=Path.Combine(AppContext.BaseDirectory,"examples");certs.Text=Path.Combine(root.Text,"certificates");LoadWorkspace();})),
            Button("Hantera aktörstyper och aktörer…",ManageActors),new TextBlock{Text="Spara eventuella anropsändringar före aktörshanteringen; aktuellt anrop läses in på nytt efter ändringar.",TextWrapping=TextWrapping.Wrap},Label("Konfiguration (JSON)"),Button("Spara JSON och läs in",()=>{NeedWorkspace();var c=JsonSerializer.Deserialize<Configuration>(configuration.Text,Workspace.Json)??throw new InvalidDataException("Tom JSON");workspace!.Save(c);LoadWorkspace();})
        }};
        var settingsGrid=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};settingsGrid.Children.Add(settingsPanel);Grid.SetRow(configuration,1);settingsGrid.Children.Add(configuration);configuration.SyntaxHighlighting=HighlightingManager.Instance.GetDefinition("JavaScript");
        var nav=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),Margin=new Thickness(12)};
        nav.Children.Add(new StackPanel{Spacing=8,Children={Label("Miljö"),env,Label("Aktörstyp"),type,Label("Aktör"),actors,Button("Hantera aktörer…",ManageActors),actorInfo,password,remember,Button("Glöm sparat lösenord",()=>{if(actor?.Certificate is {} file){settings.Forget(workspace!.CertificatePath(file));password.Text="";}}),Label("Anrop"),Button("Nytt anrop",NewRequest)}});
        Grid.SetRow(requests,1);nav.Children.Add(requests);
        var bar=new Grid{ColumnDefinitions=new ColumnDefinitions("100,*,Auto,Auto"),ColumnSpacing=8};bar.Children.Add(method);Grid.SetColumn(url,1);bar.Children.Add(url);Grid.SetColumn(send,2);bar.Children.Add(send);Grid.SetColumn(cancel,3);bar.Children.Add(cancel);
        var reqTop=new StackPanel{Spacing=8,Children={Label("Aktuellt API-anrop"),name,bar,Label("Headers (namn: värde)"),headers,Row(bodyEnabled,negative),Row(Button("Generera body",Generate),seed,Button("Formatera XML",()=>body.Text=XmlTools.Format(body.Text)),Button("Validera",ValidateBody),Button("Spara anrop",SaveRequest)),Row(Label("XSD"),schema,Button("Välj XSD…",async()=>await BrowseSchema()),Button("Läs rotelement",LoadRoots)),Row(roots,Button("Skapa XML-skelett",Skeleton))}};
        var tabs=new TabControl{ItemsSource=new TabItem[]{new(){Header="Body",Content=body},new(){Header="Mall",Content=template},new(){Header="Mallhjälp",Content=new ScrollViewer{Content=new TextBlock{Text=Help,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(16)}}}}};
        var requestPanel=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),Margin=new Thickness(12)};requestPanel.Children.Add(reqTop);Grid.SetRow(tabs,1);requestPanel.Children.Add(tabs);
        var respTabs=new TabControl{ItemsSource=new TabItem[]{new(){Header="Svar",Content=response},new(){Header="Headers",Content=responseHeaders}}};
        var respPane=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),Margin=new Thickness(12)};respPane.Children.Add(Row(result,Button("Formatera XML",()=>response.Text=XmlTools.Format(response.Text))));Grid.SetRow(respTabs,1);respPane.Children.Add(respTabs);
        var main=new Grid{ColumnDefinitions=new ColumnDefinitions("250,5,*,5,*")};main.Children.Add(nav);
        var split1=new GridSplitter{ResizeDirection=GridResizeDirection.Columns,HorizontalAlignment=HorizontalAlignment.Stretch};Grid.SetColumn(split1,1);main.Children.Add(split1);
        Grid.SetColumn(requestPanel,2);main.Children.Add(requestPanel);
        var split2=new GridSplitter{ResizeDirection=GridResizeDirection.Columns,HorizontalAlignment=HorizontalAlignment.Stretch};Grid.SetColumn(split2,3);main.Children.Add(split2);Grid.SetColumn(respPane,4);main.Children.Add(respPane);
        var bottomTabs=new TabControl{ItemsSource=new TabItem[]{new(){Header="API-arbetsyta",Content=main},new(){Header="Inställningar",Content=settingsGrid}}};
        status.MinHeight=42;var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto")};layout.Children.Add(top);Grid.SetRow(bottomTabs,1);layout.Children.Add(bottomTabs);Grid.SetRow(status,2);layout.Children.Add(status);Content=layout;
        if(loadWorkspace)Guard(LoadWorkspace);
    }
    static TextBlock Label(string s)=>new(){Text=s,FontWeight=FontWeight.SemiBold};
    static WrapPanel Row(params Control[] c){var panel=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var control in c){control.Margin=new Thickness(0,0,8,4);panel.Children.Add(control);}return panel;}
    static Button Button(string title,Action a){var b=new Button{Content=title};b.Click+=(_,_)=>{try{a();}catch(Exception e){if(TopLevel.GetTopLevel(b) is MainWindow w)w.Message(e.Message);}};return b;}
    static Button Button(string title,Func<Task> a){var b=new Button{Content=title};b.Click+=async(_,_)=>{try{await a();}catch(Exception e){if(TopLevel.GetTopLevel(b) is MainWindow w)w.Message(e.Message);}};return b;}
    static Grid WithButton(TextBox t,string title,Func<Task> a){var g=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=8};g.Children.Add(t);var b=Button(title,a);Grid.SetColumn(b,1);g.Children.Add(b);return g;}
    void Guard(Action a){try{a();}catch(Exception e){Message(e.Message);}}
    void Message(string s)=>status.Text=s;
    void ApplyTheme()=>Application.Current!.RequestedThemeVariant=settings.Theme switch{"Ljust"=>ThemeVariant.Light,"Mörkt"=>ThemeVariant.Dark,_=>ThemeVariant.Default};
    async Task Browse(TextBox target){var folders=await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions{AllowMultiple=false});if(folders.Count>0)target.Text=folders[0].TryGetLocalPath();}
    async Task BrowseSchema(){NeedWorkspace();var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{AllowMultiple=false,FileTypeFilter=[new FilePickerFileType("XSD"){Patterns=["*.xsd"]}]});if(files.Count>0 && files[0].TryGetLocalPath() is {} file){var rel=Path.GetRelativePath(workspace!.Root,file);workspace.FilePath(rel);schema.Text=rel;LoadRoots();}}
    void NeedWorkspace(){if(workspace==null||config==null)throw new InvalidOperationException("Välj en arbetsyta först.");}
    void LoadWorkspace()
    {
        if(cancellation!=null)throw new InvalidOperationException("Avbryt anropet innan arbetsytan byts.");
        var w=new Workspace(root.Text??"",certs.Text??"");var c=w.Load();
        settings.Root=w.Root;settings.Certificates=w.Certificates;settings.Save();
        ApplyConfiguration(w,c);
        Message("Arbetsyta inläst.");
    }
    static int IndexOrFirst(int preferred,int count)=>preferred>=0?preferred:count>0?0:-1;
    void ApplyConfiguration(Workspace w,Configuration c,string? environmentId=null,string? typeId=null,string? actorId=null,string? requestId=null)
    {
        workspace=w;config=c;
        configuration.Text=File.ReadAllText(w.FilePath("metellus.json"));
        loading=true;
        try
        {
            env.ItemsSource=c.Environments.Select(x=>x.Name).ToArray();
            env.SelectedIndex=IndexOrFirst(c.Environments.FindIndex(x=>x.Id==environmentId),c.Environments.Count);
            type.ItemsSource=c.ActorTypes.Select(x=>x.Name).ToArray();
            type.SelectedIndex=IndexOrFirst(c.ActorTypes.FindIndex(x=>x.Id==typeId),c.ActorTypes.Count);
        }
        finally{loading=false;}
        RefreshActors(actorId,requestId);
    }
    async Task ManageActors()
    {
        NeedWorkspace();
        if(cancellation!=null)throw new InvalidOperationException("Avbryt anropet innan aktörerna redigeras.");
        var w=workspace!;
        var saved=w.Load();
        if(configuration.Text!=File.ReadAllText(w.FilePath("metellus.json")) ||
           JsonSerializer.Serialize(config,Workspace.Json)!=JsonSerializer.Serialize(saved,Workspace.Json))
            throw new InvalidOperationException("Konfigurationen eller ett nytt anrop har osparade ändringar. Spara eller läs in arbetsytan först.");
        var envId=env.SelectedIndex>=0?config!.Environments[env.SelectedIndex].Id:null;
        var typeId=type.SelectedIndex>=0?TypeId:null;
        var actorId=actor?.Id;
        var requestId=current?.Id;
        var dialog=new ActorManagementWindow(w,typeId,actorId);
        await dialog.ShowDialog(this);
        if(!dialog.Changed)return;
        var updated=w.Load();
        var newType=updated.Actors.FirstOrDefault(a=>a.Id==actorId)?.Type??typeId;
        ApplyConfiguration(w,updated,envId,newType,actorId,requestId);
        Message("Aktörskonfiguration sparad och inläst. Anropet har lästs in på nytt.");
    }
    void RefreshActors(string? actorId=null,string? requestId=null)
    {
        if(config==null)return;
        var id=type.SelectedIndex>=0?config.ActorTypes[type.SelectedIndex].Id:"";
        var a=config.Actors.Where(x=>x.Type==id).ToList();
        var q=config.Requests.Where(x=>x.ActorType==id).ToList();
        loading=true;
        try
        {
            actors.ItemsSource=a.Select(x=>x.Name).ToArray();
            actors.SelectedIndex=IndexOrFirst(a.FindIndex(x=>x.Id==actorId),a.Count);
            requests.ItemsSource=q.Select(x=>x.Name).ToArray();
            requests.SelectedIndex=IndexOrFirst(q.FindIndex(x=>x.Id==requestId),q.Count);
        }
        finally{loading=false;}
        // Clear stale references before selecting from the new list.
        current=null; actor=null;
        ChooseActor();SelectRequest();
    }
    string TypeId=>config!.ActorTypes[type.SelectedIndex].Id;
    void ChooseActor()
    {
        if(config==null)return;
        actor=actors.SelectedIndex<0||type.SelectedIndex<0?null:config.Actors.Where(a=>a.Type==TypeId).ElementAt(actors.SelectedIndex);
        actorInfo.Text=actor?.Certificate is {} cert?"Klientcertifikat: "+cert:"Inget klientcertifikat";
        password.Text="";if(actor?.Certificate is {} path)password.Text=settings.Password(workspace!.CertificatePath(path))??"";
        RefreshHeaders();RefreshAddress();
    }
    void NewRequest()
    {
        NeedWorkspace();if(type.SelectedIndex<0)throw new InvalidOperationException("Välj aktörstyp.");
        var q=new RequestDefinition(Guid.NewGuid().ToString("N"),"Nytt anrop",TypeId,"GET","");
        config!.Requests.Add(q);loading=true;
        var list=config.Requests.Where(x=>x.ActorType==TypeId).ToList();
        requests.ItemsSource=list.Select(x=>x.Name).ToArray();requests.SelectedIndex=list.Count-1;loading=false;SelectRequest();
        Message("Nytt anrop – fyll i namn, URL och övriga fält, spara sedan.");
    }
    void SelectRequest()
    {
        if(config==null)return;
        current=requests.SelectedIndex<0||type.SelectedIndex<0?null:config.Requests.Where(q=>q.ActorType==TypeId).ElementAt(requests.SelectedIndex);
        name.Text=current?.Name??"";method.Text=current?.Method??"GET";schema.Text=current?.Schema??"";
        template.Text=current?.Template is {} f?File.ReadAllText(workspace!.FilePath(f)):"";
        body.Text=current?.Body??"";bodyEnabled.IsChecked=current?.Body!=null||current?.Template!=null;
        RefreshAddress();RefreshHeaders();if(template.Text.Length>0&&actor!=null)Generate();
    }
    void RefreshAddress()
    {
        if(config==null)return;
        url.Text=current!=null&&env.SelectedIndex>=0?ApiClient.Url(config.Environments[env.SelectedIndex],current).AbsoluteUri:"";
        contextInfo.Text=$"{env.SelectedItem}  /  {type.SelectedItem}  /  {actors.SelectedItem}";
    }
    void RefreshHeaders(){headers.Text=current!=null&&actor!=null?string.Join("\n",ApiClient.Headers(current,actor).Select(p=>$"{p.Key}: {p.Value}")):"";}
    Dictionary<string,string> ReadHeaders()
    {
        var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in (headers.Text??"").Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {var i=line.IndexOf(':');if(i<=0)throw new InvalidDataException("Header måste anges namn: värde.");h[line[..i].Trim()]=line[(i+1)..].Trim();}
        return h;
    }
    void Generate(){NeedWorkspace();if(actor==null)throw new InvalidOperationException("Välj aktör.");body.Text=new TemplateEngine(workspace!).Render(template.Text,config!,actor,string.IsNullOrWhiteSpace(seed.Text)?null:int.Parse(seed.Text));bodyEnabled.IsChecked=true;Message("Body genererad. Det som visas skickas.");}
    void ValidateBody(){var issues=XmlTools.Validate(body.Text,string.IsNullOrWhiteSpace(schema.Text)?null:XmlTools.LoadSchema(workspace!,schema.Text));Message(issues.Count==0?"XML är giltig.":string.Join("\n",issues));}
    void LoadRoots(){NeedWorkspace();var s=XmlTools.LoadSchema(workspace!,schema.Text??"");roots.ItemsSource=XmlTools.Roots(s);roots.SelectedIndex=0;Message("Välj rotelement.");}
    void Skeleton(){NeedWorkspace();if(roots.SelectedItem is not XmlQualifiedName q)throw new InvalidOperationException("Välj rotelement.");body.Text=XmlTools.Skeleton(XmlTools.LoadSchema(workspace!,schema.Text!),q);bodyEnabled.IsChecked=true;Message("XML-skelett skapat; komplettera och validera.");}
    void SaveRequest()
    {
        NeedWorkspace();if(current==null||actor==null||env.SelectedIndex<0)throw new InvalidOperationException("Välj ett anrop.");
        var baseUri=new Uri(config!.Environments[env.SelectedIndex].Bases[current.Base].TrimEnd('/')+"/");
        var u=new Uri(url.Text!);
        if(!baseUri.IsBaseOf(u))throw new InvalidDataException("Anropets URL ligger inte under miljöns basadress.");
        var h=ReadHeaders();foreach(var p in actor.Headers??[]) if(h.TryGetValue(p.Key,out var value)&&value==p.Value)h.Remove(p.Key);
        string? path=current.Template;
        if(!string.IsNullOrWhiteSpace(template.Text))
        {path??=$"templates/{current.Id}.xml";var file=workspace!.FilePath(path);Directory.CreateDirectory(Path.GetDirectoryName(file)!);File.WriteAllText(file,template.Text);}
        else path=null;
        var updated=current with{Name=name.Text??current.Name,Method=method.Text??"GET",Endpoint=baseUri.MakeRelativeUri(u).ToString(),Headers=h,Body=path==null&&bodyEnabled.IsChecked==true?body.Text:null,Template=path,Schema=string.IsNullOrWhiteSpace(schema.Text)?null:schema.Text};
        config.Requests[config.Requests.IndexOf(current)]=updated;workspace!.Save(config);current=updated;loading=true;var visible=config.Requests.Where(q=>q.ActorType==TypeId).ToList();requests.ItemsSource=visible.Select(q=>q.Name).ToArray();requests.SelectedIndex=visible.IndexOf(updated);loading=false;configuration.Text=File.ReadAllText(workspace.FilePath("metellus.json"));Message("Anrop sparat.");
    }
    async Task Send()
    {
        if(cancellation!=null)return;
        try
        {
            NeedWorkspace();if(actor==null)throw new InvalidOperationException("Välj aktör.");
            var uri=new Uri(url.Text??"");
            if(env.SelectedIndex<0||current==null)throw new InvalidOperationException("Välj miljö och anrop.");
            var allowed=new Uri(config!.Environments[env.SelectedIndex].Bases[current.Base]);
            if(uri.Scheme!=allowed.Scheme||uri.Authority!=allowed.Authority||!string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("URL måste ligga på vald miljös server.");
            var h=ReadHeaders();var payload=bodyEnabled.IsChecked==true?body.Text:null;
            if(payload!=null&&negative.IsChecked!=true&&(payload.TrimStart().StartsWith("<")||!string.IsNullOrWhiteSpace(schema.Text)))
            {var errors=XmlTools.Validate(payload,string.IsNullOrWhiteSpace(schema.Text)?null:XmlTools.LoadSchema(workspace!,schema.Text));if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));}
            using X509Certificate2? cert=actor.Certificate is {} f?ApiClient.LoadCertificate(workspace!,f,password.Text):null;
            if(cert!=null&&remember.IsChecked==true)settings.Remember(workspace!.CertificatePath(actor.Certificate!),password.Text??"");
            cancellation=new CancellationTokenSource();send.IsEnabled=false;cancel.IsEnabled=true;Message("Skickar anrop…");
            var r=await ApiClient.SendAsync(uri,method.Text??"GET",h,payload,cert,cancellation.Token);
            result.Text=$"{r.Status} {r.Reason} · {r.Duration.TotalMilliseconds:0} ms";
            response.Text=r.Body;responseHeaders.Text=r.Headers;Message("Svar mottaget.");
        }
        catch(OperationCanceledException){Message("Anrop avbrutet eller timeout.");}
        catch(Exception e){Message(e.Message);}
        finally{cancellation?.Dispose();cancellation=null;send.IsEnabled=true;cancel.IsEnabled=false;}
    }
    const string Help="""
    Mallar använder Scriban. Anropa funktioner inom {{ ... }}. Använd | xml för XML-escaping.

    {{ p = person }}
    <Person><Name>{{ p.full_name | xml }}</Name><Email>{{ p.email | xml }}</Email></Person>

    {{ p = pick (rows "persons") }}
    <Employee id="{{ p.id | xml }}">{{ p.first_name | xml }}</Employee>

    {{ for p in actor.employees }}<Employee>{{ p.first_name | xml }}</Employee>{{ end }}

    {{ for i in 1..3 }}<Person>{{ first_name | xml }}</Person>{{ end }}

    Datum: {{ relative_date 0 0 -7 0 "yyyy-MM-dd" }} (år, månader, dagar, timmar, format)
    Slump: {{ number 1 10 }}, {{ text 12 }}, {{ guid }}, {{ company | xml }}, {{ street | xml }}, {{ postcode }}, {{ city | xml }}, {{ email }}
    Test-ID: {{ test_id "test_organisationer" "number" }} väljer testnummer från CSV.
    {{ test_personnummer "test_personnummer" "number" "12" }} väljer testpersonnummer ur CSV och formaterar (10, 12, 10-, 12-).
    {{ org = organization }} ger namn, adress och e-post. {{ synthetic_orgnr }} ger syntaktiskt korrekt organisationsnummer (endast isolerade format-/valideringstester).
    {{ where_rows "persons" "actor" actor.id }} ger filtrerad lista.

    CSV-rubriker är fältnamn. Samma CSV-källa kan användas av flera mallar med olika XML-strukturer. Saknade värden ger fel.
    XSD: välj lokalt schema, läs rotelement, skapa ett redigerbart skelett. Validera innan sändning eller välj negativt test för avsiktligt felaktig XML.
    """;
}
