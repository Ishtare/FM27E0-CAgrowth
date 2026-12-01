// GPL-3.0-or-later with ADDITIONAL-TERMS.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Fm24Editor
{
    enum AttributePriority { FollowRole, Core, Supporting, Standard, Low, KeepOriginal }
    enum AttributeWeightStrategy { Extreme, Smooth }

    sealed class AttributeOptimizationPreset
    {
        internal const int AttributeCount=54, MaxNameLength=64;
        internal const int MinFloor=1, MaxFloor=10, DefaultFloor=6;
        internal const string DefaultName="角色默认";
        static readonly decimal MaxWeight=decimal.MaxValue/(AttributeCount*100);
        internal static readonly AttributeOptimizationPreset Default=new AttributeOptimizationPreset(null,new AttributePriority[AttributeCount]);
        internal static readonly AttributeOptimizationPreset WeightedDefault=
            new AttributeOptimizationPreset(null,new decimal?[AttributeCount],DefaultFloor,AttributeWeightStrategy.Extreme);
        public readonly string Name;
        public readonly int Floor;
        public readonly AttributeWeightStrategy Strategy;
        readonly AttributePriority[] priorities;
        readonly decimal?[] weights;
        public bool IsWeighted { get { return weights!=null; } }

        internal AttributeOptimizationPreset(string name,AttributePriority[] priorities)
        {
            Name=name==null?null:ValidName(name);
            if(priorities==null || priorities.Length!=AttributeCount ||
                priorities.Any(value=>value<AttributePriority.FollowRole || value>AttributePriority.KeepOriginal))
                throw new InvalidDataException("属性分档方案含有无效档位。");
            this.priorities=(AttributePriority[])priorities.Clone();
        }

        internal AttributeOptimizationPreset(string name,decimal?[] weights,int floor,AttributeWeightStrategy strategy)
        {
            Name=name==null?null:ValidName(name);
            if(floor<MinFloor || floor>MaxFloor)throw new InvalidDataException("全局下限须为 1–10 的整数。");
            if(strategy!=AttributeWeightStrategy.Extreme && strategy!=AttributeWeightStrategy.Smooth)
                throw new InvalidDataException("数值方案含有未知分配策略。");
            if(weights==null || weights.Length!=AttributeCount || weights.Any(weight=>weight>MaxWeight || weight< -MaxWeight))
                throw new InvalidDataException("数值权重超出支持范围。");
            this.weights=(decimal?[])weights.Clone();
            Floor=floor;
            Strategy=strategy;
        }

        static string ValidName(string name)
        {
            name=(name??"").Trim();
            if(name.Length==0 || name.Length>MaxNameLength || name.Any(char.IsControl) || name==DefaultName)
                throw new InvalidDataException("方案名须为 1–64 个字符，且不能使用“角色默认”。");
            return name;
        }

        public AttributePriority At(int index) { return IsWeighted?AttributePriority.FollowRole:priorities[index]; }
        public decimal? WeightAt(int index) { return IsWeighted?weights[index]:null; }
        public bool HasOverrides
        {
            get
            {
                return IsWeighted
                    ? weights.Any(weight=>weight.HasValue) || Floor!=DefaultFloor || Strategy!=AttributeWeightStrategy.Extreme
                    : priorities.Any(value=>value!=AttributePriority.FollowRole);
            }
        }

        public AttributeOptimizationPreset WithPriority(int index,AttributePriority priority)
        {
            if(priorities[index]==priority)return this;
            var updated=(AttributePriority[])priorities.Clone();
            updated[index]=priority;
            return new AttributeOptimizationPreset(Name,updated);
        }

        public AttributeOptimizationPreset WithWeight(int index,decimal? weight)
        {
            return WithWeights(new[]{new KeyValuePair<int,decimal?>(index,weight)});
        }

        public AttributeOptimizationPreset WithWeights(IEnumerable<KeyValuePair<int,decimal?>> updates)
        {
            var updated=(decimal?[])weights.Clone();
            foreach(var entry in updates)updated[entry.Key]=entry.Value;
            return new AttributeOptimizationPreset(Name,updated,Floor,Strategy);
        }

        public AttributeOptimizationPreset WithWeightSettings(int floor,AttributeWeightStrategy strategy)
        {
            return new AttributeOptimizationPreset(Name,weights,floor,strategy);
        }

        public AttributeOptimizationPreset Named(string name)
        {
            name=ValidName(name);
            return IsWeighted?new AttributeOptimizationPreset(name,weights,Floor,Strategy):new AttributeOptimizationPreset(name,priorities);
        }

        public bool SameAs(AttributeOptimizationPreset other)
        {
            return other!=null && string.Equals(Name,other.Name,StringComparison.Ordinal) && IsWeighted==other.IsWeighted &&
                (IsWeighted?Floor==other.Floor && Strategy==other.Strategy && weights.SequenceEqual(other.weights):
                    priorities.SequenceEqual(other.priorities));
        }

        public static string FormatWeight(decimal? weight)
        { return weight.HasValue?weight.Value.ToString("0.############################",CultureInfo.InvariantCulture):""; }

        public static bool TryParseWeight(string text,out decimal? weight)
        {
            weight=null;
            if(string.IsNullOrWhiteSpace(text))return true;
            decimal parsed;
            if(!decimal.TryParse(text.Trim(),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out parsed) || parsed>MaxWeight || parsed< -MaxWeight)return false;
            if(parsed==0 && text.Any(c=>c>='1' && c<='9'))return false;
            weight=parsed;
            return true;
        }

        public override string ToString()
        { return IsWeighted?(Name==null?"数值权重（新建）":Name+"（数值权重）"):(Name??DefaultName); }
    }

    sealed class AttributePresetStore
    {
        internal const string FileName="attribute-optimizer-presets.xml";
        internal const string ExportExtension=".fm27-attribute-preset.xml";
        const string RootName="AttributeOptimizerPresets", TierVersion="1", MixedVersion="2";
        readonly string path;

        public AttributePresetStore(string path) { this.path=path; }

        public AttributeOptimizationPreset[] Load()
        {
            try { return Read(path); }
            catch(FileNotFoundException) { return new AttributeOptimizationPreset[0]; }
        }

        public AttributeOptimizationPreset[] Save(AttributeOptimizationPreset preset,AttributeOptimizationPreset expected=null)
        {
            if(preset==null || preset.Name==null || expected!=null &&
                !StringComparer.OrdinalIgnoreCase.Equals(preset.Name,expected.Name))
                throw new InvalidDataException("请选择有效的方案名称。");
            return Update(expected,preset);
        }

        public AttributeOptimizationPreset[] Delete(AttributeOptimizationPreset expected)
        {
            if(expected==null || expected.Name==null)
                throw new InvalidDataException("请选择要删除的本地方案。");
            return Update(expected,null);
        }

        AttributeOptimizationPreset[] Update(AttributeOptimizationPreset expected,AttributeOptimizationPreset replacement)
        {
            using(AtomicXmlFile.Lock(path))
            {
                var presets=Load().ToList();
                string name=(expected??replacement).Name;
                int index=presets.FindIndex(item=>StringComparer.OrdinalIgnoreCase.Equals(item.Name,name));
                if(expected==null && index>=0)
                    throw new InvalidDataException("已存在同名方案。请另取名称。");
                if(expected!=null && (index<0 || !expected.SameAs(presets[index])))
                    throw new InvalidDataException("本地方案已变化。请重新打开优化窗口后再试。");
                if(index>=0)presets.RemoveAt(index);
                if(replacement!=null)presets.Add(replacement);
                var updated=presets.OrderBy(item=>item.Name,StringComparer.OrdinalIgnoreCase).ToArray();
                AtomicXmlFile.Save(path,Document(updated));
                return updated;
            }
        }

        public static AttributeOptimizationPreset Import(string path)
        {
            var presets=Read(path);
            if(presets.Length!=1)throw new InvalidDataException("导入文件须包含一个属性分档方案。");
            return presets[0];
        }

        public static void Export(string path,AttributeOptimizationPreset preset)
        {
            if(!path.EndsWith(ExportExtension,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("导出文件须以 "+ExportExtension+" 结尾。");
            if(preset==null || preset.Name==null)throw new InvalidDataException("请为导出的方案命名。");
            AtomicXmlFile.Save(path,Document(new[]{preset}));
        }

        static XElement Document(IEnumerable<AttributeOptimizationPreset> presets)
        {
            return new XElement(RootName,new XAttribute("version",presets.Any(preset=>preset.IsWeighted)?MixedVersion:TierVersion),
                presets.Select(WritePreset));
        }

        static XElement WritePreset(AttributeOptimizationPreset preset)
        {
            var item=new XElement("Preset",new XAttribute("name",preset.Name));
            var indices=Enumerable.Range(0,AttributeOptimizationPreset.AttributeCount);
            if(preset.IsWeighted)
            {
                item.Add(new XAttribute("mode","weighted"),new XAttribute("floor",preset.Floor));
                if(preset.Strategy==AttributeWeightStrategy.Smooth)item.Add(new XAttribute("strategy","smooth"));
                item.Add(indices.Where(i=>preset.WeightAt(i).HasValue).Select(i=>
                    new XElement("Attribute",new XAttribute("index",i),
                        new XAttribute("weight",AttributeOptimizationPreset.FormatWeight(preset.WeightAt(i))))));
            }
            else
                item.Add(indices.Where(i=>preset.At(i)!=AttributePriority.FollowRole).Select(i=>
                    new XElement("Attribute",new XAttribute("index",i),new XAttribute("priority",preset.At(i).ToString()))));
            return item;
        }

        static AttributeOptimizationPreset[] Read(string path)
        {
            XElement root;
            try
            {
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                using(var reader=XmlReader.Create(stream,new XmlReaderSettings
                    {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*1024}))
                    root=XDocument.Load(reader).Root;
            }
            catch(XmlException ex) { throw new InvalidDataException("属性分档 XML 无法读取。"+ex.Message,ex); }

            CheckElement(root,RootName,"Preset","version");
            string version=(string)root.Attribute("version");
            if(version!=TierVersion && version!=MixedVersion)
                throw new InvalidDataException("属性分配方案版本不受支持。当前支持版本 1 与 2。");

            var result=new List<AttributeOptimizationPreset>();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in root.Elements())
            {
                var preset=version==MixedVersion && (string)item.Attribute("mode")=="weighted"
                    ? ReadWeighted(item):ReadTiers(item);
                if(!names.Add(preset.Name))throw new InvalidDataException("配置中有重复的方案名。");
                result.Add(preset);
            }
            return result.OrderBy(item=>item.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        }

        static AttributeOptimizationPreset ReadTiers(XElement item)
        {
            CheckElement(item,"Preset","Attribute","name");
            var priorities=new AttributePriority[AttributeOptimizationPreset.AttributeCount];
            var seen=new bool[priorities.Length];
            foreach(var attribute in item.Elements())
            {
                CheckElement(attribute,"Attribute",null,"index","priority");
                int index=ReadIndex(attribute,seen);
                string text=(string)attribute.Attribute("priority");
                AttributePriority priority;
                if(!Enum.TryParse(text,out priority) || Enum.GetName(typeof(AttributePriority),priority)!=text)
                    throw new InvalidDataException("属性分档方案含有未知档位。");
                priorities[index]=priority;
            }
            return new AttributeOptimizationPreset((string)item.Attribute("name")??"",priorities);
        }

        static AttributeOptimizationPreset ReadWeighted(XElement item)
        {
            CheckElement(item,"Preset","Attribute","name","mode","floor","strategy");
            int floor;
            if(!int.TryParse((string)item.Attribute("floor"),NumberStyles.None,CultureInfo.InvariantCulture,out floor))
                throw new InvalidDataException("数值方案缺少有效的全局下限。");
            string strategy=(string)item.Attribute("strategy");
            if(strategy!=null && strategy!="smooth")throw new InvalidDataException("数值方案含有未知分配策略。");
            var weights=new decimal?[AttributeOptimizationPreset.AttributeCount];
            var seen=new bool[weights.Length];
            foreach(var attribute in item.Elements())
            {
                CheckElement(attribute,"Attribute",null,"index","weight");
                int index=ReadIndex(attribute,seen);
                decimal? weight;
                if(!AttributeOptimizationPreset.TryParseWeight((string)attribute.Attribute("weight"),out weight) || !weight.HasValue)
                    throw new InvalidDataException("数值方案含有无效权重。");
                weights[index]=weight;
            }
            return new AttributeOptimizationPreset((string)item.Attribute("name")??"",weights,floor,
                strategy=="smooth"?AttributeWeightStrategy.Smooth:AttributeWeightStrategy.Extreme);
        }

        static int ReadIndex(XElement attribute,bool[] seen)
        {
            int index;
            if(!int.TryParse((string)attribute.Attribute("index"),NumberStyles.None,CultureInfo.InvariantCulture,out index) ||
                index<0 || index>=seen.Length || seen[index])
                throw new InvalidDataException("属性分配方案含有无效或重复的属性编号。");
            seen[index]=true;
            return index;
        }

        static void CheckElement(XElement element,string name,string child,params string[] attributes)
        {
            if(element==null || element.Name!=name || element.Attributes().Any(a=>!attributes.Contains(a.Name.ToString())) ||
                element.Elements().Any(e=>e.Name!=child) ||
                element.Nodes().OfType<XText>().Any(node=>!string.IsNullOrWhiteSpace(node.Value)))
                throw new InvalidDataException("属性分档 XML 格式不符，或含有未知字段（"+name+"）。");
        }
    }
}
