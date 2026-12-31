using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class RelationWindow
{
    private Control GraphPanel()
    {
        bool compact = Bounds.Height > 0 && Bounds.Height < 620;
        double nodeHeight = compact ? 54 : 66;
        double gap = compact ? 7 : 12;
        var focus = model.Nodes[model.Focus];
        var incoming = model.Graph.Edges.Where(e => e.To == model.Focus).ToArray();
        var outgoing = model.Graph.Edges.Where(e => e.From == model.Focus).ToArray();
        var back = Button(Say("返回上一级", "Back"), () => { model.Back(); DrawPage(); });
        back.Name = "GraphBack";
        back.IsEnabled = model.CanGoBack;
        var credit = Button(Say("来源与许可", "Source & license"), () =>
            Run(async ct => { await RightsDialogs.EditAsync(this, rights, [focus.Asset]); await model.LoadAsync(ct); DrawPage(); }));
        var heading = Row("Auto,*,Auto", back,
            Label(focus.RelativePath, 13, color: Muted), credit);
        var columns = new Grid { ColumnDefinitions = new("*,52,1.08*,52,*") };
        void Add(Control item, int column)
        {
            Grid.SetColumn(item, column);
            columns.Children.Add(item);
        }
        Control Side(RelationEdge[] edges, bool forward)
        {
            var side = new StackPanel { Spacing = gap, VerticalAlignment = VerticalAlignment.Center };
            if (edges.Length == 0)
                side.Children.Add(Text(forward ? Say("未发现下级引用", "No visible dependencies") :
                    Say("未发现上级引用", "No visible consumers"), true));
            foreach (var edge in edges)
            {
                var target = forward ? edge.To : edge.From;
                var item = target is { } id ? model.Nodes.GetValueOrDefault(id) : null;
                bool caution = edge.State != "resolved" || edge.Cycle;
                string title = item?.Name ?? edge.TargetKey.Split('/').Last();
                var subtitle = edge.Cycle ? Say("循环引用", "Cycle") : edge.State == "resolved" ?
                    item?.Format ?? "" : StateLabel(edge.State);
                var node = Button("", () =>
                {
                    if (item != null) { model.MoveTo(item.Asset); DrawPage(); }
                    else if (model.Broken.Contains(edge)) OpenPage(1);
                    else Tell(Problem(edge.State), true);
                });
                node.Name = (forward ? "Dependency" : "Consumer") + side.Children.Count;
                node.Classes.Add("node");
                node.Height = nodeHeight;
                if (compact) node.Padding = new Thickness(9, 4);
                node.Classes.Set("alert", caution);
                node.Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        Row("*,Auto", Label(title, 14, true), Label(subtitle, 12, color: caution ? Warning : Ready)),
                        Label(Role(edge.Role) + "   " + (item?.RelativePath ?? edge.TargetKey), 12, color: Muted)
                    }
                };
                ToolTip.SetTip(node, item?.RelativePath ?? edge.TargetKey);
                side.Children.Add(node);
            }
            return side;
        }

        Add(Side(incoming, false), 0);
        Add(new Connections(incoming, false, nodeHeight + gap), 1);
        var center = new Border
        {
            BorderBrush = Amber, BorderThickness = new Thickness(1), Background = Brush.Parse("#393229"),
            Padding = new Thickness(14, 16), CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    Row("*,Auto", Label(focus.Format, 13, true, Amber),
                        Label(Say("修订 ", "Rev ") + Short(focus.Asset.Revision), 12, color: Muted)),
                    Label(focus.Name, 17, true),
                    Label(focus.CanCopy ? Say("允许制作副本", "Processing permitted") :
                        Say("处理权待核对", "Check processing rights"), 12, color: focus.CanCopy ? Ready : Warning)
                }
            }
        };
        Add(center, 2);
        Add(new Connections(outgoing, true, nodeHeight + gap), 3);
        Add(Side(outgoing, true), 4);
        columns.MinHeight = compact ? 156 : 180;
        columns.Margin = new Thickness(0, compact ? 1 : 12);
        var headers = new Grid { ColumnDefinitions = new("*,52,1.08*,52,*") };
        void Header(string text, int column)
        {
            var title = Label(text, 13, true, Muted);
            Grid.SetColumn(title, column);
            headers.Children.Add(title);
        }
        Header(Say($"引用它的文件   {incoming.Length}", $"Used by   {incoming.Length}"), 0);
        Header(Say("当前文件", "Selected file"), 2);
        Header(Say($"它引用的文件   {outgoing.Length}", $"Uses   {outgoing.Length}"), 4);
        var bar = Stack(heading, Rule(), headers);
        var summary = Text(Say($"本次关系图含 {model.Graph.Nodes.Length} 份文件，{model.Graph.Edges.Length} 条引用。",
            $"{model.Graph.Nodes.Length} files and {model.Graph.Edges.Length} references in this graph."), true);
        var inspect = Button(Say("核对断链", "Review links"), () => OpenPage(1), model.Broken.Length > 0);
        inspect.IsVisible = model.Broken.Length > 0;
        var view = new ScrollViewer { Content = columns, VerticalContentAlignment = VerticalAlignment.Center };
        var review=Button(Say("共享依赖与反查","Shared inputs & uses"),()=>Run(ShowUsesAsync));
        review.Name="ReviewSharedInputs";
        return Section(bar,view,Row("*,Auto",summary,Line(review,inspect)));
    }

    private async Task ShowUsesAsync(CancellationToken ct)
    {
        var report=await model.InspectAsync(ct);
        ct.ThrowIfCancellationRequested();
        var panel=Stack(Text(Say("仅列出当前可见且已解析的关系。未解析、受限或尚未回读的用法仍待核实。",
            "Only visible, resolved references are listed. Other uses remain unverified."),true));
        string Caption(FileReference r)
        {
            string kind=r.Role switch
            {
                "primary"=>Say("主表示","Primary"), "preferred"=>Say("首选","Preferred"),
                "representation"=>Say("其他表示","Other representation"),"self"=>Say("当前文件","Selected"),
                _=>Role(r.Role)
            };
            var source=model.Nodes.GetValueOrDefault(r.Asset)?.Origin;
            return r.Name+"  ·  "+r.Format+"  ·  "+kind+(string.IsNullOrEmpty(source)?"":"  ·  "+source);
        }
        void SectionTitle(string zh,string en)=>panel.Children.Add(Label(Say(zh,en),14,true));
        SectionTitle("共享依赖","Shared inputs");
        foreach(var group in report.Shared)
        {
            var chain=Stack(Row("*,Auto",Label(Caption(group.File),14,true,Amber),
                Label(Say($"{group.Consumers.Length} 件可见使用者",$"{group.Consumers.Length} visible users"),12,color:Ready)));
            foreach(var user in group.Consumers)
            {
                var text=Text("↳  "+Caption(user));
                text.Margin=new Thickness(10,1,0,1);
                chain.Children.Add(text);
            }
            panel.Children.Add(new Border {Background=Brush.Parse("#302D28"),BorderBrush=Stroke,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(6),Padding=new Thickness(16,12),Child=chain});
        }
        if(report.Shared.Length==0) panel.Children.Add(Text(Say("未确认共享项","No confirmed shared inputs"),true));
        void List(FileReference[] rows)
        {
            foreach(var r in rows)
                panel.Children.Add(Text((r.Depth>1?Say("间接 · ","Indirect · "):"")+Caption(r),true));
            if(rows.Length==0) panel.Children.Add(Text(Say("暂无已确认的关系","No confirmed links"),true));
        }
        SectionTitle("引用此项","Used by");
        List(report.Consumers);
        SectionTitle("此项依赖","Inputs");
        List(report.Inputs);
        if(report.Representations.Length!=0)
        {
            SectionTitle("已确认的表示","Confirmed representations");
            List(report.Representations);
        }
        if(report.Partial) panel.Children.Add(Text(Problem("incomplete")));
        await ShowAsync(this,model.Nodes[model.Focus].Name,panel,width:650,height:560);
    }

    private sealed class Connections(RelationEdge[] edges, bool forward, double pitch) : Control
    {
        public override void Render(DrawingContext context)
        {
            var width = Bounds.Width;
            var center = Bounds.Height / 2;
            if (width <= 0) return;
            for (int i = 0; i < edges.Length; ++i)
            {
                var edge = edges[i];
                double side = center + (i - (edges.Length - 1) / 2d) * pitch;
                double left = forward ? center : side, right = forward ? side : center;
                var pen = new Pen(edge.Cycle || edge.State != "resolved" ? Warning : Brush.Parse("#8D8780"), 1.35);
                var line = new StreamGeometry();
                using (var draw = line.Open())
                {
                    draw.BeginFigure(new Point(0, left), false);
                    draw.CubicBezierTo(new Point(width * .55, left), new Point(width * .45, right),
                        new Point(width - 3, right), true);
                    draw.EndFigure(false);
                }
                context.DrawGeometry(null, pen, line);
                context.DrawLine(pen, new Point(width - 8, right - 4), new Point(width - 2, right));
                context.DrawLine(pen, new Point(width - 8, right + 4), new Point(width - 2, right));
            }
        }
    }
}
