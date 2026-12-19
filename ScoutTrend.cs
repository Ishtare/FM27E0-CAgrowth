// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    // The horizontal axis is elapsed in-game time, including gaps between observations.
    sealed class ScoutTrend : Panel
    {
        ScoutPoint[] points=new ScoutPoint[0];
        int start,end;
        internal Action<int> PickEnd;
        internal ScoutTrend()
        {
            Name="CareerTrend";
            Dock=DockStyle.Bottom;
            BackColor=Color.FromArgb(244,248,254);
            DoubleBuffered=ResizeRedraw=true;
            AccessibleName="CA 趋势，点击选择终点，也可以使用上方日期框";
            Cursor=Cursors.Hand;
        }

        internal void SetRange(ScoutPoint[] rows,int first,int last)
        {
            points=rows;
            start=first;
            end=last;
            Invalidate();
        }

        internal PointF[] Coordinates()
        {
            if(points.Length<2)return new PointF[0];
            int low=points.Min(p=>p.Ca)-1, high=points.Max(p=>p.Ca)+1;
            double days=Math.Max(1,(points.Last().Day-points[0].Day).TotalDays);
            float inset=Font.Height*3.5f;
            float span=Math.Max(1,ClientSize.Width-inset*2);
            return points.Select(p=>new PointF(inset+(float)((p.Day-points[0].Day).TotalDays/days)*span,
                Font.Height+6+Math.Max(1,ClientSize.Height-2*Font.Height-12)*(high-p.Ca)/(float)(high-low))).ToArray();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if(e.Button!=MouseButtons.Left || PickEnd==null || points.Length<2)return;
            var chart=Coordinates();
            PickEnd(Enumerable.Range(start,chart.Length-start).OrderBy(i=>Math.Abs(chart[i].X-e.X)).First());
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var chart=Coordinates();
            if(chart.Length<2)return;
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var line=new Pen(Color.FromArgb(132,149,173),2))
            using(var focus=new Pen(MainForm.UiAccent,3))
            using(var dot=new SolidBrush(MainForm.UiAccent))
            {
                g.DrawLines(line,chart);
                for(int i=start+1;i<=end;i++)g.DrawLine(focus,chart[i-1],chart[i]);
                foreach(int i in new[]{start,end})g.FillEllipse(dot,chart[i].X-4,chart[i].Y-4,8,8);
            }
            TextRenderer.DrawText(g,"CA 趋势    "+points.Min(p=>p.Ca)+" – "+points.Max(p=>p.Ca)+"    点击曲线选择终点",
                Font,new Point(6,2),MainForm.UiMuted);
            foreach(int i in new[]{0,chart.Length-1})
            {
                string label=points[i].Day.ToString("yyyy-MM-dd")+"   CA "+points[i].Ca;
                int x=i==0?6:Width-6-TextRenderer.MeasureText(label,Font).Width;
                TextRenderer.DrawText(g,label,Font,new Point(x,Height-Font.Height-3),MainForm.UiInk);
            }
        }
    }
}
