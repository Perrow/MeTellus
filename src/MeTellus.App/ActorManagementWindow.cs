using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MeTellus.Core;
using System.Text.Json;

namespace MeTellus.App;

public sealed class ActorManagementWindow : Window
{
    readonly ActorManagement management;
    readonly Workspace workspace;
    readonly ListBox types=new(),actors=new();
    readonly TextBlock notice=new(){TextWrapping=TextWrapping.Wrap};
    readonly Button editType=new(){Content="Redigera"},deleteType=new(){Content="Ta bort"},
        addActor=new(){Content="Ny aktör"},editActor=new(){Content="Redigera"},deleteActor=new(){Content="Ta bort"};
    bool refreshing;
    public bool Changed {get;private set;}
    ActorType? SelectedType=>types.SelectedIndex>=0&&types.SelectedIndex<management.Configuration.ActorTypes.Count?management.Configuration.ActorTypes[types.SelectedIndex]:null;
    List<Actor> FilteredActors=>management.Configuration.Actors.Where(a=>a.Type==SelectedType?.Id).ToList();
    Actor? SelectedActor=>actors.SelectedIndex>=0&&actors.SelectedIndex<FilteredActors.Count?FilteredActors[actors.SelectedIndex]:null;

    public ActorManagementWindow(Workspace workspace,string? preferredType=null,string? preferredActor=null)
    {
        this.workspace=workspace; management=new(workspace);
        Title="Hantera aktörstyper och aktörer";Width=900;Height=620;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        types.SelectionChanged+=(_,_)=>{if(!refreshing)RefreshActors();};
        actors.SelectionChanged+=(_,_)=>{if(!refreshing)UpdateButtons();};
        editType.Click+=async(_,_)=>await GuardAsync(async()=>await EditType(SelectedType));
        deleteType.Click+=async(_,_)=>await GuardAsync(DeleteType);
        addActor.Click+=async(_,_)=>await GuardAsync(async()=>await EditActor(null));
        editActor.Click+=async(_,_)=>await GuardAsync(async()=>await EditActor(SelectedActor));
        deleteActor.Click+=async(_,_)=>await GuardAsync(DeleteActor);
        var left=Pane("Aktörstyper",types,EditorUi.Button("Ny aktörstyp",async()=>await GuardAsync(async()=>await EditType(null))),editType,deleteType);
        var right=Pane("Aktörer i vald typ",actors,addActor,editActor,deleteActor);
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("*,*"),ColumnSpacing=16};
        columns.Children.Add(left);Grid.SetColumn(right,1);columns.Children.Add(right);
        var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),Margin=new Thickness(20),RowSpacing=12};
        layout.Children.Add(new TextBlock{Text="Ändringar sparas direkt i arbetsytans metellus.json när du sparar ett formulär.",TextWrapping=TextWrapping.Wrap});
        Grid.SetRow(columns,1);layout.Children.Add(columns);
        var footer=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=12};
        footer.Children.Add(notice);var close=EditorUi.Button("Stäng",()=>Close());Grid.SetColumn(close,1);footer.Children.Add(close);
        Grid.SetRow(footer,2);layout.Children.Add(footer);Content=layout;
        Refresh(preferredType,preferredActor);
    }
    static Grid Pane(string title,ListBox list,params Control[] buttons)
    {
        var g=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        g.Children.Add(EditorUi.Label(title));Grid.SetRow(list,1);g.Children.Add(list);
        var row=EditorUi.Row(buttons);Grid.SetRow(row,2);g.Children.Add(row);return g;
    }
    void Refresh(string? typeId=null,string? actorId=null)
    {
        refreshing=true;
        types.ItemsSource=management.Configuration.ActorTypes.Select(x=>x.Name+"  ("+x.Id+")").ToArray();
        var i=management.Configuration.ActorTypes.FindIndex(x=>x.Id==typeId);
        types.SelectedIndex=i>=0?i:management.Configuration.ActorTypes.Count>0?0:-1;
        refreshing=false;RefreshActors(actorId);
    }
    void RefreshActors(string? id=null)
    {
        refreshing=true;
        var list=FilteredActors;
        actors.ItemsSource=list.Select(a=>a.Name+"  ("+a.Id+")").ToArray();
        var i=list.FindIndex(a=>a.Id==id);actors.SelectedIndex=i>=0?i:list.Count>0?0:-1;
        refreshing=false;UpdateButtons();
    }
    void UpdateButtons()
    {
        editType.IsEnabled=deleteType.IsEnabled=addActor.IsEnabled=SelectedType!=null;
        editActor.IsEnabled=deleteActor.IsEnabled=SelectedActor!=null;
    }
    async Task GuardAsync(Func<Task> action)
    {try{await action();}catch(Exception e){notice.Text=e.Message;}}
    async Task EditType(ActorType? original)
    {
        var dialog=new ActorTypeForm(management,original);
        if(await dialog.ShowDialog<bool>(this))
        {Changed=true;Refresh(dialog.SavedId,SelectedActor?.Id);notice.Text="Aktörstyp sparad.";}
    }
    async Task EditActor(Actor? original)
    {
        if(SelectedType==null)return;
        var dialog=new ActorForm(workspace,management,original,SelectedType.Id);
        if(await dialog.ShowDialog<bool>(this))
        {Changed=true;Refresh(dialog.SavedType,dialog.SavedId);notice.Text="Aktör sparad.";}
    }
    async Task DeleteType()
    {
        if(SelectedType is not {} item)return;
        var c=management.Configuration;
        if(c.Actors.Any(a=>a.Type==item.Id)||c.Requests.Any(r=>r.ActorType==item.Id))
        {notice.Text="Aktörstypen används av aktörer eller anrop och kan inte tas bort.";return;}
        if(!await EditorUi.Confirm(this,"Ta bort aktörstyp?",$"Vill du ta bort {item.Name}?"))return;
        management.DeleteType(item.Id);Changed=true;Refresh();notice.Text="Aktörstyp borttagen.";
    }
    async Task DeleteActor()
    {
        if(SelectedActor is not {} item)return;
        if(!await EditorUi.Confirm(this,"Ta bort aktör?",$"Vill du ta bort {item.Name}? Certifikatfilen och lokalt sparade lösenord tas inte bort."))return;
        management.DeleteActor(item.Id);Changed=true;Refresh(item.Type);notice.Text="Aktör borttagen.";
    }
}

internal static class EditorUi
{
    public static TextBlock Label(string text)=>new(){Text=text,FontWeight=FontWeight.SemiBold};
    public static TextBlock Hint(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,FontSize=12};
    public static Button Button(string text,Action action){var b=new Button{Content=text};b.Click+=(_,_)=>action();return b;}
    public static Button Button(string text,Func<Task> action){var b=new Button{Content=text};b.Click+=async(_,_)=>await action();return b;}
    public static WrapPanel Row(params Control[] controls)
    {
        var panel=new WrapPanel{Orientation=Orientation.Horizontal};
        foreach(var c in controls){c.Margin=new Thickness(0,0,8,4);panel.Children.Add(c);}return panel;
    }
    public static Grid Columns(string widths,params Control[] controls)
    {
        var g=new Grid{ColumnDefinitions=new ColumnDefinitions(widths),ColumnSpacing=8};
        for(int i=0;i<controls.Length;i++){Grid.SetColumn(controls[i],i);g.Children.Add(controls[i]);}
        return g;
    }
    public static Task<bool> Confirm(Window owner,string title,string message)
    {
        var dialog=new Window{Title=title,Width=460,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        dialog.Content=new StackPanel{Margin=new Thickness(20),Spacing=16,Children={
            new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap},
            Row(Button("Avbryt",()=>dialog.Close(false)),Button("Ta bort",()=>dialog.Close(true)))
        }};
        return dialog.ShowDialog<bool>(owner);
    }
    public static Grid Form(Control content,TextBlock error,Control buttons)
    {
        var g=new Grid{Margin=new Thickness(20),RowDefinitions=new RowDefinitions("*,Auto,Auto"),RowSpacing=10};
        g.Children.Add(content);Grid.SetRow(error,1);g.Children.Add(error);Grid.SetRow(buttons,2);g.Children.Add(buttons);return g;
    }
}

public sealed class ActorTypeForm:Window
{
    readonly TextBox id=new(){Watermark="Stabilt ID"},name=new(){Watermark="Visningsnamn"};
    readonly TextBlock error=new(){TextWrapping=TextWrapping.Wrap};
    public string? SavedId {get;private set;}
    public ActorTypeForm(ActorManagement management,ActorType? existing)
    {
        Title=existing==null?"Ny aktörstyp":"Redigera aktörstyp";
        Width=500;Height=320;MinWidth=400;MinHeight=260;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        id.Text=existing?.Id??""; id.IsReadOnly=existing!=null;name.Text=existing?.Name??"";
        var fields=new StackPanel{Spacing=8,Children={EditorUi.Label("ID"),id,EditorUi.Hint("ID används av anrop och aktörer och kan inte ändras efter skapande."),EditorUi.Label("Namn"),name}};
        Content=EditorUi.Form(new ScrollViewer{Content=fields},error,EditorUi.Row(
            EditorUi.Button("Spara",()=>{try{management.SaveType(existing?.Id,id.Text??"",name.Text??"");SavedId=id.Text?.Trim();Close(true);}catch(Exception e){error.Text=e.Message;}}),
            EditorUi.Button("Avbryt",()=>Close(false))));
    }
}

public sealed class ActorForm:Window
{
    readonly Workspace workspace;
    readonly ActorManagement management;
    readonly Actor? original;
    readonly TextBox id=new(){Watermark="Stabilt ID"},name=new(){Watermark="Visningsnamn"},certificate=new(){Watermark="Relativ sökväg till .pfx eller .p12"};
    readonly ComboBox type=new();
    readonly TextBlock error=new(){TextWrapping=TextWrapping.Wrap};
    readonly StackPanel headers=new(){Spacing=6},data=new(){Spacing=6},bindings=new(){Spacing=6};
    readonly List<HeaderRow> headerRows=[];
    readonly List<DataRow> dataRows=[];
    readonly List<BindingRow> bindingRows=[];
    public string? SavedId {get;private set;}
    public string? SavedType {get;private set;}

    public ActorForm(Workspace workspace,ActorManagement management,Actor? original,string typeId)
    {
        this.workspace=workspace;this.management=management;this.original=original;
        Title=original==null?"Ny aktör":"Redigera aktör";Width=840;Height=720;MinWidth=650;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        id.Text=original?.Id??"";id.IsReadOnly=original!=null;name.Text=original?.Name??"";certificate.Text=original?.Certificate??"";
        type.ItemsSource=management.Configuration.ActorTypes.Select(t=>t.Name+" ("+t.Id+")").ToArray();
        type.SelectedIndex=management.Configuration.ActorTypes.FindIndex(t=>t.Id==(original?.Type??typeId));
        foreach(var (key,value) in original?.Headers??[]) AddHeader(key,value);
        foreach(var (key,value) in original?.Data??[]) AddData(key,value);
        foreach(var (key,value) in original?.Sources??[]) AddBinding(key,value);
        var identity=new StackPanel{Spacing=8,Children={EditorUi.Label("ID"),id,EditorUi.Hint("ID används i testdata och kan inte ändras efter skapande."),EditorUi.Label("Namn"),name,EditorUi.Label("Aktörstyp"),type,EditorUi.Label("Klientcertifikat"),
            EditorUi.Columns("*,Auto,Auto",certificate,EditorUi.Button("Välj…",BrowseCertificate),EditorUi.Button("Rensa",()=>certificate.Text="")),
            EditorUi.Hint("Sökvägen är relativ till certifikatkatalogen. Certifikatlösenord anges och sparas lokalt i API-arbetsytan, aldrig här.")
        }};
        var pages=new TabControl{ItemsSource=new TabItem[]{
            new(){Header="Identitet och certifikat",Content=new ScrollViewer{Content=identity}},
            new(){Header="Headers",Content=Section("HTTP-headers skickas automatiskt för denna aktör. Lagra inga hemligheter i den delade konfigurationen.",headers,EditorUi.Button("Lägg till header",()=>AddHeader()))},
            new(){Header="Testdata",Content=Section("Fälten används som actor.fältnamn i mallar. Text lagras som text, JSON kan innehålla tal, booleska värden, objekt och listor.",data,EditorUi.Button("Lägg till datafält",()=>AddData()))},
            new(){Header="CSV-bindningar",Content=Section("Ge en befintlig CSV-källa ett namn för mallarna. Utan filterkolumn används alla rader. Med filter kan aktörens ID eller ett eget värde användas.",bindings,EditorUi.Button("Lägg till CSV-bindning",()=>AddBinding()))}
        }};
        Content=EditorUi.Form(pages,error,EditorUi.Row(EditorUi.Button("Spara aktör",Save),EditorUi.Button("Avbryt",()=>Close(false))));
    }
    static Control Section(string hint,StackPanel rows,Button add)
    {
        var panel=new StackPanel{Spacing=10,Margin=new Thickness(4),Children={EditorUi.Hint(hint),rows,add}};
        return new ScrollViewer{Content=panel};
    }
    async Task BrowseCertificate()
    {
        try
        {
            var options=new FilePickerOpenOptions{AllowMultiple=false,FileTypeFilter=[new FilePickerFileType("Klientcertifikat"){Patterns=["*.pfx","*.p12"]}]};
            if(Directory.Exists(workspace.Certificates))
                options.SuggestedStartLocation=await StorageProvider.TryGetFolderFromPathAsync(workspace.Certificates);
            var files=await StorageProvider.OpenFilePickerAsync(options);
            if(files.Count==0)return;
            var path=files[0].TryGetLocalPath()??throw new InvalidDataException("Välj en lokal fil.");
            var rel=Path.GetRelativePath(workspace.Certificates,path);workspace.CertificatePath(rel);
            certificate.Text=rel;error.Text="";
        }
        catch(Exception e){error.Text=e.Message;}
    }

    sealed record HeaderRow(TextBox Key,TextBox Value,Control Control);
    void AddHeader(string key="",string value="")
    {
        var k=new TextBox{Text=key,Watermark="Headernamn"};var v=new TextBox{Text=value,Watermark="Värde"};
        HeaderRow? row=null;
        var panel=EditorUi.Columns("*,2*,Auto",k,v,EditorUi.Button("Ta bort",()=>{headerRows.Remove(row!);headers.Children.Remove(row!.Control);}));
        row=new(k,v,panel);headerRows.Add(row);headers.Children.Add(panel);
    }
    sealed record DataRow(TextBox Key,ComboBox Kind,TextBox Value,Control Control);
    void AddData(string key="",JsonElement? value=null)
    {
        var k=new TextBox{Text=key,Watermark="Fältnamn"};
        var kind=new ComboBox{ItemsSource=new[]{"Text","JSON"},SelectedIndex=value==null||value.Value.ValueKind==JsonValueKind.String?0:1};
        var v=new TextBox{Text=value==null?"":value.Value.ValueKind==JsonValueKind.String?value.Value.GetString():value.Value.GetRawText(),Watermark="Värde",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=64};
        DataRow? row=null;
        var panel=new StackPanel{Spacing=4,Children={EditorUi.Columns("*,Auto,Auto",k,kind,EditorUi.Button("Ta bort",()=>{dataRows.Remove(row!);data.Children.Remove(row!.Control);})),v}};
        row=new(k,kind,v,panel);dataRows.Add(row);data.Children.Add(panel);
    }
    sealed record BindingRow(TextBox Key,ComboBox Source,TextBox Column,CheckBox ActorId,TextBox Value,Control Control);
    void AddBinding(string key="",DataBinding? binding=null)
    {
        var k=new TextBox{Text=key,Watermark="Mallnamn (t.ex. employees)"};
        var sourceNames=management.Configuration.Sources.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToList();
        var s=new ComboBox{ItemsSource=sourceNames,SelectedIndex=binding==null?(sourceNames.Count>0?0:-1):sourceNames.IndexOf(binding.Source)};
        var c=new TextBox{Text=binding?.FilterColumn??"",Watermark="Filterkolumn (valfri)"};
        var useActor=new CheckBox{Content="Använd aktörens ID",IsChecked=binding?.FilterValue==null};
        var v=new TextBox{Text=binding?.FilterValue??"",Watermark="Eget filtervärde",IsEnabled=useActor.IsChecked!=true};
        useActor.IsCheckedChanged+=(_,_)=>v.IsEnabled=useActor.IsChecked!=true;
        BindingRow? row=null;
        var panel=new StackPanel{Spacing=4,Children={EditorUi.Columns("*,*,Auto",k,s,EditorUi.Button("Ta bort",()=>{bindingRows.Remove(row!);bindings.Children.Remove(row!.Control);})),EditorUi.Columns("*,Auto,*",c,useActor,v)}};
        row=new(k,s,c,useActor,v,panel);bindingRows.Add(row);bindings.Children.Add(panel);
    }
    static void AddUnique<T>(Dictionary<string,T> target,string? key,T value,string kind)
    {
        if(string.IsNullOrWhiteSpace(key))throw new InvalidDataException(kind+" måste ha ett namn.");
        if(!target.TryAdd(key.Trim(),value))throw new InvalidDataException("Dubblerat namn: "+key);
    }
    void Save()
    {
        try
        {
            if(type.SelectedIndex<0)throw new InvalidDataException("Välj aktörstyp.");
            var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var r in headerRows)AddUnique(h,r.Key.Text,r.Value.Text??"","Header");
            var d=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var r in dataRows)
            {
                JsonElement value;
                if(r.Kind.SelectedIndex==0)value=JsonSerializer.SerializeToElement(r.Value.Text??"");
                else {using var json=JsonDocument.Parse(r.Value.Text??"");value=json.RootElement.Clone();}
                AddUnique(d,r.Key.Text,value,"Datafält");
            }
            var b=new Dictionary<string,DataBinding>(StringComparer.Ordinal);
            foreach(var r in bindingRows)
            {
                var source=r.Source.SelectedItem as string??throw new InvalidDataException("Välj CSV-källa för "+r.Key.Text);
                var column=string.IsNullOrWhiteSpace(r.Column.Text)?null:r.Column.Text.Trim();
                AddUnique(b,r.Key.Text,new DataBinding(source,column,column==null||r.ActorId.IsChecked==true?null:r.Value.Text??""),"CSV-bindning");
            }
            var actor=new Actor(id.Text??"",name.Text??"",management.Configuration.ActorTypes[type.SelectedIndex].Id,certificate.Text,
                h.Count==0?null:h,d.Count==0?null:d,b.Count==0?null:b);
            management.SaveActor(original?.Id,actor);SavedId=actor.Id.Trim();SavedType=actor.Type;Close(true);
        }
        catch(Exception e){error.Text=e.Message;}
    }
}
