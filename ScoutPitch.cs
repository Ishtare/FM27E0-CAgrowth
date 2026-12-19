// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class ScoutPitch : Panel
    {
        readonly ToolTip tips=new ToolTip();
        readonly Button[] shirts=new Button[11];
        int[] slots;
        internal Action<int> Inspect;

        internal ScoutPitch()
        {
            Name="ScoutPitch";
            AccessibleName="首发阵型图，点击位置返回深度表中的对应行";
            DoubleBuffered=true;
            ResizeRedraw=true;
            AutoScroll=true;
            Dock=DockStyle.Fill;
            BackColor=Color.FromArgb(16,80,67);
            for(int i=0;i<shirts.Length;i++)
            {
                int slot=i;
                var b=new Button{Name="Slot"+i,FlatStyle=FlatStyle.Flat,AutoEllipsis=true,UseMnemonic=false,
                    UseVisualStyleBackColor=false,TextAlign=ContentAlignment.MiddleCenter,TabIndex=i};
                b.FlatAppearance.BorderSize=0;
                b.Click+=delegate {if(Inspect!=null)Inspect(slot);};
                shirts[i]=b;
                Controls.Add(b);
            }
            SizeChanged+=delegate {ArrangePitch();};
            FontChanged+=delegate {ArrangePitch();};
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)tips.Dispose();
            base.Dispose(disposing);
        }

        internal void Populate(int[] positions,WorkspaceGrid grid)
        {
            slots=positions;
            for(int i=0;i<slots.Length;i++)
            {
                var row=grid.Rows[i];
                var player=row.Tag as Player;
                string pos=row.Cells[0].Value.ToString();
                string name=player==null?"空缺":player.ChineseName??player.Name;
                var b=shirts[i];
                b.Text=pos+(player==null?"":"  ·  "+row.Cells[2].Value)+"\n"+name;
                b.ForeColor=player==null?MainForm.UiErrorInk:MainForm.UiInk;
                b.BackColor=player==null?Color.FromArgb(255,232,224):Color.FromArgb(244,252,249);
                b.AccessibleName=pos+" · "+row.Cells[1].Value;
                tips.SetToolTip(b,b.AccessibleName+"\n其他人选："+row.Cells[5].Value+"\n点击查看该位置的人员深度");
            }
            ArrangePitch();
        }

        // Lay out players by line, from forwards to goalkeeper. Wingbacks flank the midfield.
        internal static int[][] Lines(int[] positions)
        {
            var lines=new[]{5,4,4,4,4,3,2,2,2,1,1,1,0,2,2};
            var sides=new[]{0,0,-1,0,1,0,-1,0,1,-1,0,1,0,-2,2};
            return Enumerable.Range(0,positions.Length).GroupBy(i=>lines[positions[i]]).OrderBy(g=>g.Key)
                .Select(g=>g.OrderBy(i=>sides[positions[i]]).ToArray()).ToArray();
        }

        void ArrangePitch()
        {
            if(slots==null)return;
            var lines=Lines(slots);
            int h=Font.Height*2+12,gap=6;
            var min=new Size(lines.Max(l=>l.Length)*(Font.Height*7+gap)+gap,lines.Length*(h+gap)+gap);
            if(AutoScrollMinSize!=min)AutoScrollMinSize=min;
            int width=Math.Max(min.Width,ClientSize.Width),height=Math.Max(min.Height,ClientSize.Height);
            for(int r=0;r<lines.Length;r++)
            {
                var line=lines[r];
                int step=(width-gap)/line.Length;
                int card=Math.Min(Font.Height*14,step-gap);
                for(int c=0;c<line.Length;c++)
                    shirts[line[c]].SetBounds(AutoScrollPosition.X+(width*(2*c+1)/line.Length-card)/2,
                        AutoScrollPosition.Y+(height*(2*r+1)/lines.Length-h)/2,card,h);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;
            int w=Math.Max(ClientSize.Width,AutoScrollMinSize.Width),h=Math.Max(ClientSize.Height,AutoScrollMinSize.Height);
            if(w<12 || h<12)return;
            g.TranslateTransform(AutoScrollPosition.X,AutoScrollPosition.Y);
            using(var stripe=new SolidBrush(Color.FromArgb(21,93,76)))
                for(int i=0;i<10;i+=2)g.FillRectangle(stripe,0,i*h/10,w,h/10);
            using(var pen=new Pen(Color.FromArgb(110,182,154),1.5f))
            {
                g.DrawRectangle(pen,4,4,w-9,h-9);
                g.DrawLine(pen,4,h/2,w-5,h/2);
                int radius=Math.Min(w,h)/7;
                g.DrawEllipse(pen,w/2-radius,h/2-radius,2*radius,2*radius);
                g.DrawRectangle(pen,w/4,4,w/2,h/6);
                g.DrawRectangle(pen,w/4,h-5-h/6,w/2,h/6);
            }
        }
    }
}
