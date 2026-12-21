using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Shijing.Wpf;

// Fixed height rows allow a jump to be measured using only the viewport and its two neighboring screens.
public sealed class FixedRowsPanel : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty UnitProperty=DependencyProperty.Register(
        nameof(Unit),typeof(double),typeof(FixedRowsPanel),
        new FrameworkPropertyMetadata(210d,FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double Unit { get=>(double)GetValue(UnitProperty); set=>SetValue(UnitProperty,value); }
    public bool CanVerticallyScroll {get;set;}
    public bool CanHorizontallyScroll {get;set;}
    public ScrollViewer? ScrollOwner {get;set;}
    public double HorizontalOffset=>0;
    public double ExtentWidth=>ViewportWidth;
    public double ExtentHeight {get;private set;}
    public double ViewportWidth {get;private set;}
    public double ViewportHeight {get;private set;}
    public double VerticalOffset {get;private set;}
    int first;
    double requested;
    bool changed;
    double HeightPerRow=>double.IsFinite(Unit)?Math.Max(140,Unit):210;
    double Limit=>Math.Max(0,ExtentHeight-ViewportHeight);

    protected override Size MeasureOverride(Size available)
    {
        var owner=ItemsControl.GetItemsOwner(this);
        int count=owner?.Items.Count??0;
        double row=HeightPerRow;
        var width=double.IsFinite(available.Width)?available.Width:Math.Max(0,owner?.ActualWidth??0);
        var height=double.IsFinite(available.Height)?available.Height:Math.Max(row,owner?.ActualHeight??0);
        double extent=count*row;
        changed|=ExtentHeight!=extent||ViewportWidth!=width||ViewportHeight!=height;
        ExtentHeight=extent;ViewportHeight=height;ViewportWidth=width;
        requested=Math.Clamp(requested,0,Limit);
        var children=InternalChildren;
        var generator=ItemContainerGenerator;
        if(generator==null)return new Size(width,height);
        int margin=(int)Math.Ceiling(2*height/row);
        first=Math.Max(0,(int)Math.Floor(requested/row)-margin);
        int end=Math.Min(count,(int)Math.Ceiling((requested+height)/row)+margin);
        for(int i=children.Count-1;i>=0;i--)
        {
            var where=new GeneratorPosition(i,0);
            int index=generator.IndexFromGeneratorPosition(where);
            if(index>=first && index<end)continue;
            if(index>=0)
            {
                if(generator is IRecyclingItemContainerGenerator pool)pool.Recycle(where,1);
                else generator.Remove(where,1);
            }
            RemoveInternalChildRange(i,1);
        }
        if(first<end)
        {
            var start=generator.GeneratorPositionFromIndex(first);
            using(generator.StartAt(start,GeneratorDirection.Forward,true))
            {
                for(int i=first;i<end;i++)
                {
                    var child=(UIElement)generator.GenerateNext(out bool fresh);
                    int pos=i-first;
                    // A recycled container may be detached even when the generator reports it as existing.
                    if(fresh || pos>=children.Count || !ReferenceEquals(children[pos],child))
                    {
                        if(pos==children.Count)AddInternalChild(child);
                        else InsertInternalChild(pos,child);
                        generator.PrepareItemContainer(child);
                    }
                    child.Measure(new Size(width,row));
                }
            }
        }
        return new Size(width,Math.Min(height,extent));
    }

    protected override Size ArrangeOverride(Size available)
    {
        for(int i=0;i<InternalChildren.Count;i++)
            InternalChildren[i].Arrange(new Rect(0,(first+i)*HeightPerRow-requested,available.Width,HeightPerRow));
        // Publish the offset only once the corresponding controls have actually been arranged.
        if(VerticalOffset!=requested || changed)
        {
            VerticalOffset=requested;changed=false;
            ScrollOwner?.InvalidateScrollInfo();
        }
        return available;
    }

    protected override void OnItemsChanged(object sender,ItemsChangedEventArgs e)
    {
        base.OnItemsChanged(sender,e);
        if(e.Action==NotifyCollectionChangedAction.Reset)
        {
            if(InternalChildren.Count>0)RemoveInternalChildRange(0,InternalChildren.Count);
            requested=0;
        }
        else if(e.ItemUICount>0 && e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move)
        {
            int start=e.Action==NotifyCollectionChangedAction.Move?e.OldPosition.Index:e.Position.Index;
            if(start>=0 && start<InternalChildren.Count)RemoveInternalChildRange(start,Math.Min(e.ItemUICount,InternalChildren.Count-start));
        }
        InvalidateMeasure();
    }

    // A column change can replace the rows before the new extent is measured.
    // Keep the pixel request until MeasureOverride can clamp against that extent.
    internal void ReflowAt(double offset)
    {
        requested=Math.Max(0,offset);
        InvalidateMeasure();
    }
    public void SetVerticalOffset(double offset)
    {
        if(double.IsNaN(offset))return;
        double next=Math.Clamp(offset,0,Limit);
        if(next==requested)return;
        requested=next;
        InvalidateMeasure();
    }
    protected override void BringIndexIntoView(int index)
    {
        var top=index*HeightPerRow;
        if(top<requested || top+HeightPerRow>requested+ViewportHeight)
            SetVerticalOffset(top);
    }
    public Rect MakeVisible(Visual visual,Rect rect)
    {
        if(rect.IsEmpty || !IsAncestorOf(visual))return Rect.Empty;
        var area=visual.TransformToAncestor(this).TransformBounds(rect);
        var before=VerticalOffset;
        if(area.Top<0)SetVerticalOffset(before+area.Top);
        else if(area.Bottom>ViewportHeight)SetVerticalOffset(before+area.Bottom-ViewportHeight);
        area.Offset(0,before-requested);
        return Rect.Intersect(area,new Rect(0,0,ViewportWidth,ViewportHeight));
    }
    public void LineUp()=>SetVerticalOffset(requested-HeightPerRow/3);
    public void LineDown()=>SetVerticalOffset(requested+HeightPerRow/3);
    public void MouseWheelUp()=>SetVerticalOffset(requested-HeightPerRow*Wheel);
    public void MouseWheelDown()=>SetVerticalOffset(requested+HeightPerRow*Wheel);
    double Wheel=>SystemParameters.WheelScrollLines<0?ViewportHeight/HeightPerRow:SystemParameters.WheelScrollLines/3d;
    public void PageUp()=>SetVerticalOffset(requested-ViewportHeight);
    public void PageDown()=>SetVerticalOffset(requested+ViewportHeight);
    public void SetHorizontalOffset(double offset){}
    public void LineLeft(){}
    public void LineRight(){}
    public void MouseWheelLeft(){}
    public void MouseWheelRight(){}
    public void PageLeft(){}
    public void PageRight(){}
}
