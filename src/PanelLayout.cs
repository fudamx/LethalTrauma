using System;

namespace LethalTrauma;

// Shared layout for the Unity overlay and the off-game rendering check.
internal abstract class PanelLayout
{
    internal const int Width = 540, Height = 304, StripHeight = 62;
    internal const uint Ink = 0x140C08, Card = 0x291607, Edge = 0x834318;
    internal const uint Text = 0xFFBD74, Muted = 0xE98A44, Accent = 0xFF8127;
    internal const uint Good = 0xFFAD53, Danger = 0xFF4632;
    protected abstract void Box(int x, int y, int w, int h, uint color);
    protected abstract void Label(int x, int y, int w, int size, string text, uint color, bool bold = false, bool right = false);

    private void Brackets(int x, int y, int w, int h, uint tint, int side=15)
    {
        for (int i=0; i<2; i++)
            for (int j=0; j<2; j++)
            {
                Box(x+i*(w-side),y+j*(h-3),side,3,tint);
                Box(x+i*(w-3),y+j*(h-side),3,side,tint);
            }
    }

    private void Bars(int x,int y,int width,int h,float value,uint tint,int count)
    {
        for (int i=0;i<count;i++)
        {
            int dx=i*width/count;
            Box(x+dx,y,(i+1)*width/count-dx-2,h,i < count*value ? tint : Edge);
        }
    }

    internal static string Name(Limb limb) => limb switch
    {
        Limb.LeftLeg => "Left leg", Limb.RightLeg => "Right leg",
        Limb.LeftArm => "Left arm", Limb.RightArm => "Right arm", _ => "Head"
    };

    private static uint Tint(Condition value) => value == Condition.Broken || value == Condition.Missing ? Danger :
        value == Condition.Splinted ? Accent : Good;

    internal static string Completed(Care care) => care switch
    {
        Care.Oxygen=>"Air restored", Care.Relief=>"Pain relief / 45 s",
        Care.Pressure=>"Bleeding stopped", Care.Tank=>"Oxygen reserve ready", Care.Prosthetic or Care.Bionic=>"Prosthesis attached", Care.Epinephrine=>"Epinephrine injected", Care.Transfusion=>"Blood restored",
        Care.Bandage => "Dressing applied", Care.Ship => "Wounds and fractures treated",
        Care.Wake => "Conscious again", _ => "Splint applied"
    };

    internal static string Reason(Blackout cause) => cause switch
    {
        Blackout.Cardiac => "cardiac arrest", Blackout.Air => "out of air", Blackout.Bleeding => "blood loss",
        Blackout.Fall => "fall", Blackout.Hit => "impact",
        Blackout.Blast => "blast", _ => "shock"
    };

    internal static string ActionName(Care c) => c switch
    {
        Care.LeftArm=>"Splint left arm", Care.RightArm=>"Splint right arm",
        Care.LeftLeg=>"Splint left leg", Care.RightLeg=>"Splint right leg",
        Care.Oxygen=>"Oxygen", Care.Relief=>"Pain relief",
        Care.Pressure=>"Pressure dressing", Care.Tank=>"Connect tank", Care.Prosthetic or Care.Bionic=>"Fit prosthesis", Care.Epinephrine=>"Inject", Care.Transfusion=>"Transfusion",
        Care.Bandage => "Bandage", Care.Leg => "Splint leg", Care.Arm => "Splint arm",
        Care.Wake => "Revive", Care.Ship => "Ship treatment", _ => ""
    };

    private static string Hint(TraumaState body, bool ship, string key)
    {
        if (body.Treatment != Care.None) return ActionName(body.Treatment) + "  /  " + (int)(body.Progress*100) + "%";
        if((body.State()&Report.Injured)!=0)
            return ship?"["+key+"] Ship treatment / 6 s":"[LMB] Use held supply";
        return body.Injured?"Limbs restored in orbit":"No injuries";
    }

    private void LimbRow(TraumaState body, Limb limb, int y)
    {
        var condition = body.Display(limb);
        if(TraumaState.Specific(body.Focus) && TraumaState.Area(body.Focus)==limb)
        {
            Box(199,y-3,322,24,Card);
            Box(198,y-3,3,24,Accent);
        }
        string state = condition == Condition.Missing ? "MISSING" : condition == Condition.Broken ? "BROKEN" : condition == Condition.Splinted ? "SPLINTED" : "OK";
        Box(204, y + 31, 314, 1, Edge);
        var chart=body.Subject==""?body.Details:body.ExamDetails;
        var site=chart.Worst(limb);
        if(site!=Site.None && condition!=Condition.Missing)
        {
            if(condition!=Condition.Splinted) state=Anatomy.Label(chart[site]);
            string parts="";
            for(int i=0;i<3;i++)
            {
                var area=Anatomy.Part(limb,i);
                if(chart[area]!=0) parts+=(parts==""?"":"/")+Anatomy.Name(area);
            }
            Label(204,y,168,15,((int)limb%2==0?"Left ":"Right ")+parts,Text);
        }
        else Label(204, y, 178, 17, Name(limb), Text);
        Label(378, y, 140, 16, state, site!=Site.None && condition==Condition.Healthy?Accent:Tint(condition), true, true);
    }

    private void Silhouette(TraumaState body)
    {
        Box(20, 66, 164, 221, Card);
        Brackets(20,66,164,221,Muted,10);
        for (int i=0;i<8;i++) Box(46,90+i*22,112,1,0x522905);
        for (int i = 0; i < 10; i++) Box(29, 79 + i*20, i % 3 == 0 ? 11 : 5, 1, Edge);
        for (int i = 0; i < 10; i++) Box(i % 3 == 0 ? 164 : 170, 79 + i*20, i % 3 == 0 ? 11 : 5, 1, Edge);
        Box(88, 85, 28, 26, Muted);
        Box(92, 81, 20, 34, Muted);
        Box(85, 94, 34, 10, Edge);
        Box(91, 94, 22, 10, Muted);
        Box(80, 119, 44, 37, Muted);
        Box(84, 146, 36, 34, Muted);
        Box(84, 181, 36, 7, Muted);
        // Twin cylinders and harness, seen from behind. Screen left is the player's left.
        Box(87, 124, 30, 43, Edge);
        for (int i = 0; i < 2; i++)
        {
            int x = 90 + i*13;
            Box(x, 128, 11, 34, Text);
            Box(x, 134, 11, 4, Edge);
            Box(x, 152, 11, 4, Edge);
            uint arm = Tint(body.Display(i == 0 ? Limb.LeftArm : Limb.RightArm));
            uint leg = Tint(body.Display(i == 0 ? Limb.LeftLeg : Limb.RightLeg));
            int a = i == 0 ? 63 : 127;
            if (body.Display(i == 0 ? Limb.LeftArm : Limb.RightArm)==Condition.Missing)
            {
                Box(a-1,123,16,5,Danger);
                Box(a-1,135,16,2,Danger);
            }
            else
            {
            Box(a, 121, 14, 14, arm);
            Box(a - 2 + i*4, 129, 14, 25, arm);
            Box(a - 4 + i*8, 157, 14, 23, arm);
            Box(a - 4 + i*8, 183, 14, 11, arm);
            }
            int l = 83 + i*21;
            if (body.Display(i == 0 ? Limb.LeftLeg : Limb.RightLeg)==Condition.Missing)
            {
                Box(l,190,17,5,Danger);
                Box(l,202,17,2,Danger);
                continue;
            }
            Box(l, 190, 17, 26, leg);
            Box(l - 1 + i*2, 219, 17, 23, leg);
            Box(l - 5 + i*6, 244, 21, 10, leg);
        }

    }

    internal static string PatientVitals(int reading)=>reading==0?"Scanning...":
        $"Blood {(reading>>8)&127}%   SpO2 {(reading>>22)&127}%   {reading&255} BPM";

    internal static string Priority(Report state,bool remote,string wake)
    {
        if((state&Report.Head)!=0) return "No vital signs";
        if((state&Report.Heavy)!=0) return "[LMB] Pressure Bandage";
        if((state&Report.Blood)!=0) return "[LMB] Bandage";
        if((state&Report.LowAir)!=0) return "[LMB] Oxygen";
        if((state&Report.Down)!=0) return remote?"["+wake+"] Revive":"";
        if((state&Report.Internal)!=0) return "Evacuate to ship";
        if((state&(Report.Leg|Report.Arm))!=0)
            return "[LMB] "+ActionName(TraumaState.Exact((state&Report.Leg)!=0?Care.Leg:Care.Arm,state));
        if((state&Report.Hurting)!=0) return "[LMB] Pain relief";
        return "";
    }

    internal void Full(TraumaState body, int health, bool ship, string careKey)
    {
        Box(0, 0, Width, Height, Ink);
        Brackets(0,0,Width,Height,Accent,23);
        Box(20, 25, 20, 6, Accent);
        Box(27, 18, 6, 20, Accent);
        bool remote=body.Subject!="";
        if(remote) health=body.ExamHealth;
        var state=remote?body.Exam:body.State();
        string who=remote?body.Subject:"Self";
        Label(22,41,160,14,who.Substring(0,Math.Min(16,who.Length)),Accent);
        Label(54, 12, 118, 20, health + " HP", Text, true);
        Bars(204,24,314,8,Math.Min(100,Math.Max(0,health))*.01f, health <= 30 ? Danger : Good,32);
        Silhouette(body);
        var chart=remote?body.ExamDetails:body.Details;
        if(chart[Site.Neck]!=0) Box(92,113,20,6,Danger);
        if(chart[Site.Abdomen]!=0) Box(87,169,30,7,Danger);
        if(chart[Site.Eye]!=0) Box(92,91,20,5,Danger);
        if(chart[Site.Ear]!=0) Box(84,93,5,11,Danger);
        var symptoms=chart.Symptoms();
        if(symptoms!="") Label(22,264,164,12,symptoms,Danger,true);
        if((state&Report.Concussion)!=0) Box(91,94,22,10,Danger);
        if((state&(Report.Ribs|Report.Lung))!=0) Box(81,132,42,6,Danger);
        if((state&Report.Internal)!=0) Box(87,169,30,7,Danger);
        if((state&Report.Pelvis)!=0) Box(84,181,36,7,Danger);
        if(remote)
        {
            Label(204,40,314,14,PatientVitals(body.Reading),Text);
        }
        else Label(204,40,314,15,$"Blood {body.Blood:0%}   Pain {body.FeltPain:0%}   Shock {body.Shock:0%}",body.Blood<=.6f?Danger:Text);
        if((state&Report.Blood)!=0) Label(204,62,180,15,(state&Report.Heavy)==0?"Light bleeding":"Heavy bleeding",Danger,true);
        if((state&Report.Down)!=0) Label(380,62,138,14,"Unconscious",Danger,true,true);
        else if(!remote && body.ReliefSeconds>0) Label(374,62,144,14,$"Relief {Math.Ceiling(body.ReliefSeconds)}s",Good,true,true);
        else if(remote && body.Reading!=0) Label(380,62,138,14,$"Pain {(body.Reading>>15)&127}%",Text,false,true);
        string next=Priority(state,remote,body.ExamKey);
        int patient=remote?body.Reading:body.Monitor;
        if(TraumaState.DoseStage(patient)>=2) Label(204,81,314,13,TraumaState.Warning(patient),Danger,true);
        else if(TraumaState.Covered(body.ExamSockets)!=0) Label(204,81,314,12,TraumaState.Devices(body.ExamSockets),Accent,true);
        else if(!remote) Label(204,81,314,13,body.Life.Precision,Text);
        else if(body.Treatment==Care.None) Label(204,81,314,13,next,Accent,true);
        LimbRow(body, Limb.LeftArm, 104);
        LimbRow(body, Limb.RightArm, 140);
        LimbRow(body, Limb.LeftLeg, 176);
        LimbRow(body, Limb.RightLeg, 212);
        if (body.Treatment != Care.None)
        {
            Label(204,250,314,16,ActionName(body.Treatment),Good);
            Box(204,281,(int)(314*body.Progress),4,Good);
        }
        else if((state&RegionalInjuries.Mask)!=0)
        {
            Label(204,248,314,14,RegionalInjuries.Summary(state),Accent,true);
            Label(204,273,314,13,(state&Report.Internal)!=0?"Internal bleeding / return to ship":
                (state&RegionalInjuries.Mask)==Report.Concussion?"Rest / temporary symptoms":"Return to ship for treatment",Danger);
        }
        else
        {
            Label(204,248,314,15,!remote && next!=""?next:"[LMB] Use held supply",Accent,true);
            Label(204,273,314,13,remote?"Aim at patient to assist":"Aim away to treat yourself",Muted);
        }
    }

    internal void Strip(TraumaState body, bool ship, string notice, string statusKey, string careKey)
    {
        Box(0, 0, Width, StripHeight, Ink);
        bool helping = body.Treatment != Care.None;
        Box(0, 0, 4, StripHeight, helping ? Good : body.Bleeding > 0 ? Danger : Accent);
        string title = helping ? "Treating / stand still" : notice != "" ? notice : "Bleeding";
        Label(18, 4, 502, 17, title.Length > 45 ? title.Substring(0,42) + "…" : title, Text, true);
        Label(18, 30, 365, 15, Hint(body, ship, careKey), Accent);
        Label(381, 30, 142, 15, "[" + statusKey + "] Inspect", Muted, true, true);
        if (helping) Box(0, StripHeight-4, (int)(Width*body.Progress), 4, Good);
    }

    internal const int BeltWidth = 222, BeltHeight = 74;
    internal void Belt(TraumaState body, string breathe, string blink)
    {
        const uint orange = Accent;
        uint air = body.Life.Air < .25f ? Danger : orange;
        Box(0,0,BeltWidth,BeltHeight,Ink);
        Brackets(0,0,BeltWidth,BeltHeight,Accent,7);
        Label(7,0,124,13, "[" + breathe + "] INHALE", air, true);
        Label(115,0,99,13, body.Life.AirGauge, air,true,true);
        Bars(9,22,205,5,body.Life.Air,air,23);
        Label(7,48,207,12,body.Life.PulseText,body.Life.Pulse>=150?Danger:Accent,true);
        uint eye = body.Life.EyesClosed ? Danger : Muted;
        Label(7,28,139,12,"[" + blink + "] BLINK",eye,true);
        Label(138,28,76,12,body.Life.EyeCue,eye,true,true);
    }

    protected void SupplyIcon(Supply item, int x, int y)
    {
        const uint paper = 0xFFEBD0, fold = 0xCEBA98, shade = 0x75543D;
        if (item == Supply.Bandage)
        {
            Box(x+35,y+37,16,8,fold);
            Box(x+3,y+8,37,29,fold);
            Box(x+7,y+6,30,35,paper);
            Box(x+4,y+12,35,23,paper);
            Box(x+7,y+5,29,10,fold);
            Box(x+12,y+3,19,14,fold);
            Box(x+14,y+7,15,6,shade);
            Box(x+4,y+24,35,6,0xC64E34);
            Box(x+18,y+20,7,15,0xC64E34);
        }
        else if (item == Supply.Splint)
        {
            Box(x+6,y+1,13,44,Accent);
            Box(x+25,y+1,13,44,Accent);
            Box(x+14,y+1,5,44,0xD47831);
            Box(x+33,y+1,5,44,0xD47831);
            Box(x+3,y+9,38,7,paper);
            Box(x+3,y+31,38,7,paper);
            Box(x+28,y+9,7,7,fold);
            Box(x+28,y+31,7,7,fold);
        }
    }

    internal void Grid(MedicalKit bag, CaseMenu menu, string cycle, string pickup, string drop, string toggle)
    {
        const int w = CaseMenu.Width;
        Box(0,0,w,CaseMenu.Height,Ink);
        Brackets(0,0,w,CaseMenu.Height,Accent,21);
        Box(23,26,20,6,Accent);
        Box(30,19,6,20,Accent);
        Label(55,14,226,21,"MEDIC BAG",Text,true);
        Label(244,16,102,17,(4-bag.Count(Supply.Empty))+" / 4",Muted,true,true);
        Box(w-46,15,28,28,Card);
        Label(w-38,14,23,19,"×",Text,true);
        Label(24,46,372,13,"[ MEDICAL SUPPLIES ONLY ]",Muted,true);
        for (int i = 0; i < MedicalKit.Size; i++)
        {
            var item = bag[i];
            int x = CaseMenu.Left(i), y = CaseMenu.Top(i);
            bool selected = bag.Selected == i;
            uint border = menu.Hover == i ? Good : selected ? Accent : Edge;
            Box(x,y,CaseMenu.W,CaseMenu.H,selected ? 0x4C250Bu : Card);
            Brackets(x,y,CaseMenu.W,CaseMenu.H,border,selected ? 24 : 14);
            if (selected) Box(x+8,y+CaseMenu.H-6,CaseMenu.W-16,2,Accent);
            Label(x+10,y+3,30,13,(i+1).ToString("00"),selected ? Accent : Muted,true);
            if (item == Supply.Empty)
            {
                Box(x+80,y+53,20,2,Edge);
                Label(x+58,y+75,92,14,"EMPTY",Muted);
                continue;
            }
            if (menu.Drag != i) SupplyIcon(item,x+68,y+17);
            Label(x+9,y+74,104,17,MedicalKit.Name(item),Text,true);
            Label(x+103,y+76,66,14,(MedicalKit.BasePounds(item)/2)+" lb",Good,true,true);
        }
        Label(24,320,215,16,"Payload",Text,true);
        Label(221,320,175,16,(int)(bag.Pounds*2)+" → "+(int)bag.Pounds+" lb   −50%",Good,true,true);
        Box(24,355,372,1,Edge);
        Label(24,362,380,14,"LMB  Move      RMB  Drop",Muted);
        Label(24,388,380,14,"[E] Grab  [RMB] Drop  ["+toggle+"] Close",Accent,true);
        if (menu.Drag >= 0) SupplyIcon(bag[menu.Drag],menu.MouseX-22,menu.MouseY-23);
    }
}
