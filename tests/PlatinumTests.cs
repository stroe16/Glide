using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Xml.Serialization;

namespace Glide
{
    internal static class PlatinumTests
    {
        static void Assert(bool value,string label)
        {
            if (!value) throw new Exception(label);
        }

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Unexpected action accepted.");
        }

        static Setting Fake(string key,string actual,string goal)
        {
            string value=actual;
            var option=new Setting { Key=key,Label=key,Goal=goal,Read=()=>value,
                Write=(expected,next)=>{ Assert(expected==value,"Stale simulated write"); value=next; } };
            option.Inspect();
            return option;
        }

        static void Registry()
        {
            Assert(DesktopOptions.Binary(null)==null,"No missing registry creation");
            Assert(DesktopOptions.Binary(1)=="on" && DesktopOptions.Binary(0)=="off","Binary flags");
            Reject(()=>DesktopOptions.Binary("1"));
            Reject(()=>DesktopOptions.Binary(2));
            const string raw="VRROptimizeEnable=0;SwapEffectUpgradeEnable=0;AutoHDREnable=1;";
            string next=DesktopOptions.UpdateFlip(raw,"off","on");
            Assert(next=="VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;AutoHDREnable=1;","Preserve adjacent graphics settings");
            Assert(DesktopOptions.UpdateFlip(next,"on","off")==raw,"Restore graphics options");
            Assert(DesktopOptions.FlipState(null)==null && DesktopOptions.FlipState("AutoHDREnable=1;")==null,"Do not override defaults");
            Reject(()=>DesktopOptions.FlipState(raw+"SwapEffectUpgradeEnable=1;"));
            Reject(()=>DesktopOptions.FlipState("SwapEffectUpgradeEnable=5;"));
            Reject(()=>DesktopOptions.UpdateFlip(raw,"on","off"));
        }

        static void Combined()
        {
            var prefs=new Preferences();
            var plan=new Plan { Settings=new List<Setting>{
                Fake("power.ac",SystemOptions.Best,SystemOptions.Best),
                Fake("effects.windows","on","off"),
                Fake("startup.Medal","fake",""),
                Fake("registry.transparency","on","off"),
                Fake("gaming.mode","off","on"),
                Fake("gaming.flip",null,"on"),
                Fake("input.delay","1","0"),
                Fake("input.mouse","6,10,1","6,10,0"),
                Fake("network.rss","enabled","enabled"),
                Fake("network.tcp","restricted","normal"),
                Fake("service.maps","delayed-auto","demand")
            }};
            var none=new HashSet<string>();
            var omitted=new HashSet<string>{"input.mouse"};
            var standard=plan.Selected(prefs,none);
            Assert(standard.Single().Key=="effects.windows","No automatic advanced changes");
            var list=plan.Extended(prefs,none,omitted);
            Assert(list.Count==6 && list.All(s=>s.Key!="input.mouse" && s.Group!="startup"),"Only selected settings");
            int writes=0;
            var engine=new Engine(prefs,p=>writes++);
            Reject(()=>engine.Apply(list,false,true,true));
            Reject(()=>engine.Apply(list,false,true));
            Assert(writes==0 && !prefs.History.Any(),"No unattended Platinum action");
            var run=engine.Apply(list,false,false,true);
            Assert(run.Platinum && run.Pending==6 && run.Errors==0 && list.All(s=>s.Read()==s.Goal),"Combined apply");
            Assert(run.Changes.All(c=>c.Describe().Contains("→")),"Readable history");
            engine.Undo(run,plan.Settings);
            Assert(run.Pending==0 && list.All(s=>s.Read()==s.Before),"Combined undo");
        }

        static void PreviousBuild()
        {
            // A v1.0 entry, before the Platinum field existed.
            const string xml="<Preferences><Effects>false</Effects><History><Session><Changes><Change><Key>effects.windows</Key>"+
                "<Label>Window motion</Label><Before>on</Before><After>off</After><Applied>true</Applied></Change></Changes></Session></History></Preferences>";
            using (var stream=new StringReader(xml))
            {
                var old=(Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(stream);
                var run=old.History.Single();
                Assert(!old.Effects && !run.Platinum && Engine.CanUndo(old,run),"Load version 1.0 history");
                var original=Fake("effects.windows","off","off");
                new Engine(old,p=>{}).Undo(run,new List<Setting>{original});
                Assert(original.Read()=="on" && run.Pending==0,"Preserve old undo");
            }
        }

        public static int Main()
        {
            try
            {
                Registry(); Combined(); PreviousBuild();
                Console.WriteLine("Platinum plan, registry defaults, combined undo, legacy history and Auto care isolation passed.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
