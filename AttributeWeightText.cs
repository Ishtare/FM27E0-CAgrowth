// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;

namespace Fm24Editor
{
    static class AttributeWeightText
    {
        static readonly char[] Separators={'=',':','：','\t'};

        internal static bool TryApply(string text,AttributeOptimizationPreset draft,RoleAttributeTiers tiers,
            out AttributeOptimizationPreset updated,out string error)
        {
            var names=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<AttributeOptimizationPreset.AttributeCount;i++)
            {
                string entry=FmLayout.Attrs[i];
                int separator=entry.IndexOf('|');
                string english=separator<0?entry:entry.Substring(0,separator);
                string chinese=Zh.Attr(entry);
                AddName(names,english,i);
                AddName(names,chinese,i);
                if(english.EndsWith(" (GK)",StringComparison.Ordinal))
                {
                    AddName(names,english.Substring(0,english.Length-5),i);
                    int qualifier=chinese.IndexOf('（');
                    if(qualifier<0)qualifier=chinese.IndexOf('(');
                    if(qualifier>0)AddName(names,chinese.Substring(0,qualifier).TrimEnd(),i);
                }
            }
            int marking;
            if(names.TryGetValue("Marking",out marking) && marking>=0)AddName(names,"盯人",marking);

            var lines=(text??"").Split(new[]{"\r\n","\n","\r"},StringSplitOptions.None);
            var parsed=new Dictionary<int,decimal?>();
            var seen=new HashSet<int>();
            var errors=new List<string>();
            for(int i=0;i<lines.Length;i++)
            {
                string line=lines[i].Trim();
                if(line.Length==0)continue;
                int split=line.IndexOfAny(Separators);
                if(split<0)
                {
                    errors.Add(LineError(i,"缺少属性名与权重间的分隔符。"));
                    continue;
                }
                string name=line.Substring(0,split).Trim();
                int index;
                decimal? weight;
                if(!names.TryGetValue(name,out index) || index<0)
                    errors.Add(LineError(i,"未知或不明确的属性名 "+name+"。"));
                else if(!seen.Add(index))
                    errors.Add(LineError(i,"重复指定 "+name+"。"));
                else if(tiers.ForcedProtectionOf(index)!=null)
                    errors.Add(LineError(i,name+" 已锁定。"+tiers.ForcedProtectionOf(index)+"。"));
                else if(!AttributeOptimizationPreset.TryParseWeight(line.Substring(split+1),out weight) || !weight.HasValue)
                    errors.Add(LineError(i,name+" 需要有效数字，例如 -1.5、0 或 8.5。"));
                else parsed.Add(index,weight);
            }
            if(parsed.Count==0 && errors.Count==0)errors.Add("请至少输入一项属性和数值权重。");
            error=string.Join(Environment.NewLine,errors);
            updated=errors.Count==0?draft.WithWeights(parsed):draft;
            return errors.Count==0;
        }

        static void AddName(Dictionary<string,int> names,string name,int index)
        {
            int existing;
            names[name]=names.TryGetValue(name,out existing) && existing!=index?-1:index;
        }

        static string LineError(int index,string reason)
        { return "第 "+(index+1)+" 行  "+reason; }
    }
}
