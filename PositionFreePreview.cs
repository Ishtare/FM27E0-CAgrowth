// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
// Estimate only. See docs/position-free.md for the pure upstream policy and package limitations.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Fm24Editor
{
    sealed class PositionFreePreview
    {
        // Match the plugin's evaluation order, excluding the legacy sweeper slot.
        static readonly int[] Order={0,4,2,3,14,13,5,8,6,7,11,9,10,12};
        readonly PositionAbility original;
        readonly int[] slots;
        readonly PositionAbility[] isolated;

        internal PositionFreePreview(byte[] positions)
        {
            original=new PositionAbility(positions);
            slots=Order.Where(i=>positions[i]>=2).ToArray();
            isolated=slots.Select(i=>{
                var only=new byte[15];only[i]=positions[i];
                return new PositionAbility(only);
            }).ToArray();
        }

        internal int Estimate(byte[] attributes,int cap,out int slot)
        {
            double rank;
            return Calculate(attributes,cap,false,out slot,out rank);
        }
        internal int EstimateForAllocation(byte[] attributes,int cap,out double rank)
        {
            int slot;
            return Calculate(attributes,cap,true,out slot,out rank);
        }
        int Calculate(byte[] attributes,int cap,bool ranking,out int slot,out double rank)
        {
            rank=0;
            if(cap<0 || cap>20)throw new ArgumentOutOfRangeException("cap");
            if(cap==0)
            {
                slot=-1;
                return ranking?original.EstimateForAllocation(attributes,out rank):original.Estimate(attributes,out slot);
            }
            if(attributes[24]>100 || attributes[25]>100)throw new InvalidDataException("双脚数据异常。");
            var capped=(byte[])attributes.Clone();
            int strong=capped[24]>=capped[25]?24:25, weak=49-strong;
            capped[weak]=(byte)Math.Min((int)capped[weak],cap*5);
            byte[] alternate=null;
            if(capped[strong]<100)
            {
                alternate=(byte[])capped.Clone();
                alternate[strong]=100;
            }
            return Isolated(capped,alternate,ranking,out slot,out rank);
        }
        internal int PositionsOnly(byte[] attributes,out int slot)
        {
            double rank;
            return Isolated(attributes,null,false,out slot,out rank);
        }
        int Isolated(byte[] capped,byte[] alternate,bool ranking,out int slot,out double rank)
        {
            if(slots.Length==0)throw new InvalidDataException("缺少可核对的有效位置。");
            // Choose the less costly virtual-foot pair per position before comparing positions.
            // Never use the minimum of two whole-player maxima: the limiting position can change.
            int best=0;slot=-1;rank=double.NegativeInfinity;
            for(int i=0;i<isolated.Length;i++)
            {
                double first=0,other=0;
                int score=ranking?isolated[i].EstimateForAllocation(capped,out first):isolated[i].Estimate(capped);
                if(alternate!=null)
                {
                    int second=ranking?isolated[i].EstimateForAllocation(alternate,out other):isolated[i].Estimate(alternate);
                    score=Math.Min(score,second);
                    first=Math.Min(first,other);
                }
                rank=Math.Max(rank,first);
                if(score>best){ best=score;slot=slots[i]; }
            }
            return best;
        }
    }

    sealed class PositionFreePage : TabPage
    {
        readonly NumericUpDown cap=new NumericUpDown{Name="PositionFreeCap",AccessibleName="逆足计费上限",Minimum=1,Maximum=20,Value=10,Width=65,Anchor=AnchorStyles.Left};
        readonly TextBox text=new TextBox{Name="PositionFreeReport",ReadOnly=true,Multiline=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,
            BackColor=Color.White,ForeColor=MainForm.UiInk,TabIndex=1};
        readonly FlowLayoutPanel bar=new FlowLayoutPanel{Name="PositionFreeBar",AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,WrapContents=true};
        PositionFreeConfig config;
        readonly Button open=new Button{Name="ReadPositionFreeConfig",Text="模拟其他文件…",AutoSize=true,TabIndex=3};
        internal readonly Button Detect=new Button{Name="DetectPositionFree",Text="重新检测补丁",AutoSize=true,TabIndex=0};
        AttributeOptimizationResult plan;
        internal PositionFreePage() : base("补丁 RCA 对照")
        {
            Name="PositionFreePage";Padding=new Padding(4);BackColor=Color.White;
            MainForm.StyleButton(open);MainForm.StyleButton(Detect);
            cap.TabIndex=2;
            bar.Controls.AddRange(new Control[]{Detect,new Label{Text="模拟上限",AutoSize=true,Anchor=AnchorStyles.Left},cap,open});
            Controls.Add(text);Controls.Add(bar);
            cap.ValueChanged+=delegate{Render();};
            open.Click+=delegate{
                using(var file=new OpenFileDialog{Title="选择位置减免插件配置",Filter="位置减免配置|foot_ca_free.cfg",RestoreDirectory=true})
                {
                    if(file.ShowDialog(this)!=DialogResult.OK)return;
                    try
                    {
                        PositionFreeConfig.CheckPair(file.FileName);
                        config=PositionFreeConfig.Decode(PositionFreeConfig.ReadSmall(file.FileName));
                        if(config.Cap>0)cap.Value=config.Cap;
                    }
                    catch(Exception ex){config=null;MessageBox.Show(this,ex.Message,"未读取配置",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                    Render();
                }
            };
        }
        internal void ShowPlan(AttributeOptimizationResult value)
        {
            bool first=plan==null;
            plan=value;
            var detected=plan==null?null:plan.Billing.Config;
            open.Visible=detected==null;
            if(first && detected!=null && detected.Cap>0)cap.Value=detected.Cap;
            Render();
        }

        internal static string BudgetLine(int target,int cost,int original)
        {
            string difference="相对原版减免 "+(original-cost)+" 点。";
            if(target==cost)return difference+"现有属性已用完目标 CA，剩余 0 点。";
            return difference+(target>cost?"分配前可用 "+(target-cost):"原属性仍超出目标 "+(cost-target))+" 点。";
        }
        void Render()
        {
            text.Clear();
            if(plan==null)return;
            try
            {
                var model=new PositionFreePreview(plan.Positions);
                var s=new System.Text.StringBuilder();
                s.AppendLine((plan.Billing.Cap>0?"已自动核对，当前按补丁估算  ·  ":"当前方案  ·  ")+plan.Billing.Status);
                s.AppendLine("当前 CA "+plan.SourceCa+"    目标 CA "+plan.TargetCa+"    原版 RCA "+plan.VanillaBefore+" → "+plan.VanillaAfter);
                if(plan.Billing.Config!=null)
                {
                    if(plan.Billing.Cap>0)
                    {
                        s.AppendLine("补丁 RCA "+plan.BeforeRca+" → "+plan.AfterRca+"    逆足计费上限 "+plan.Billing.Cap+"/20");
                        if(plan.LimitVanilla && plan.VanillaBefore>200)
                            s.AppendLine("原属性已超过原版 RCA 200 上限。请用重新分配预览修正，保留特点无法降低原值。");
                        else s.AppendLine(BudgetLine(plan.TargetCa,plan.BeforeRca,plan.VanillaBefore));
                        if(plan.LimitVanilla)s.AppendLine("原版 RCA 上限 200。减免后的剩余额度可能无法全部使用。");
                        if(plan.Billing.Config.Scope=="human_club")
                            s.AppendLine("仅执教俱乐部时，游戏内编辑器可能仍显示原版推荐能力"+(plan.VanillaBefore>200?"（界面最高显示 200）":"")+"。");
                    }
                    else s.AppendLine("已读取游戏目录配置，本方案未使用减免。"+plan.Billing.Config.Description);
                }
                s.AppendLine("更改配置后可点「重新检测补丁」，无需选择文件。");
                if(plan.Conflict!=null)s.AppendLine("当前方案未通过预算检查，以下均按原属性估算。");
                if(config!=null)
                {
                    s.AppendLine("读取时的文件设置（未确认游戏加载）");
                    s.AppendLine(config.Description);
                    if(config.Scope=="human_club")s.AppendLine("仅模拟符合条件的队员。游戏界面可能仍显示原版 RCA。");
                    Append(s,model,"文件设置",config.Cap);
                }
                s.AppendLine();
                s.AppendLine("以下仅模拟，调整上限不会更改配置或提交方案。");
                s.AppendLine("当前属性 → 方案属性    ·    相对原版的方案差额");
                int slot;
                int positionBefore=model.PositionsOnly(plan.Before,out slot),positionAfter=model.PositionsOnly(plan.After,out slot);
                s.AppendLine("仅免位置（理论）    "+positionBefore+" → "+positionAfter+"    差额 "+(plan.VanillaAfter-positionAfter).ToString("+0;-0;0"));
                Append(s,model,"温和",10);
                Append(s,model,"完全",1);
                Append(s,model,"自定义", (int)cap.Value);
                s.AppendLine();
                s.AppendLine("仅免位置用于拆分成本，插件没有该独立开关。上限 20 仍有惯用脚保护。停用或观察时两项减免均关闭。");
                s.AppendLine("差额为原版 RCA 减去模拟 RCA，不代表 CA 直接上涨。未模拟月度分配或临时状态。");
                text.Text=s.ToString();
            }
            catch(InvalidDataException ex){text.Text=ex.Message;}
        }
        void Append(System.Text.StringBuilder s,PositionFreePreview model,string title,int limit)
        {
            int a,b;
            int before=model.Estimate(plan.Before,limit,out a),after=model.Estimate(plan.After,limit,out b);
            s.AppendLine(title+(limit==0?"":" "+limit+"/20")+"    "+before+" → "+after+"    差额 "+(plan.VanillaAfter-after).ToString("+0;-0;0")+
                "    "+Zh.Z(FmLayout.Positions[a])+(a==b?"":" → "+Zh.Z(FmLayout.Positions[b])));
        }
    }
}
