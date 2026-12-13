namespace LethalTrauma;

internal static class BoneNames
{
    internal static Report Sleeve(string name)
    {
        if(Match(name,Limb.LeftArm)) return Report.LostLeftArm;
        if(Match(name,Limb.RightArm)) return Report.LostRightArm;
        return Report.None;
    }

    internal static bool CanMaskSleeve(Report loss,int changed,int remaining) =>
        (loss==Report.LostLeftArm || loss==Report.LostRightArm) && changed>0 && remaining>0;

    // Project the belt back towards the wearer. Preserve the boot contact points.
    internal static float Waist(float height)
    {
        float t=System.Math.Clamp((height-.38f)/.58f,0f,1f);
        return t*t*(3-2*t);
    }

    internal static bool InvalidMask(int total,int hidden,bool possibleSleeves,Report state)
    {
        if(total<=0) return true;
        if(possibleSleeves && (state&~Report.LostArms)==0)
            return state!=Report.LostArms && hidden>=total;
        return hidden>=total*0.94f;
    }

    // Common generic Unity, Blender and Mixamo skeletons, including first-person sleeves.
    internal static bool Match(string name, Limb part)
    {
        var key = name.ToLowerInvariant().Replace("mixamorig:","").Replace("_","").Replace(".","").Replace("-","").Replace(" ","");
        if (part == Limb.Head) return key == "head" || key == "spine004" || key == "head001";
        bool left = part == Limb.LeftArm || part == Limb.LeftLeg;
        string side = left ? "l" : "r", full = left ? "left" : "right";
        if (part == Limb.LeftLeg || part == Limb.RightLeg) return
            key == "thigh"+side || key == side+"thigh" || key == full+"upleg" || key == "leg"+side+"upper" ||
            key == "upperleg"+side || key == full+"upperleg" || key == side+"upperleg";
        return key == "arm"+side+"upper" || key == "upperarm"+side || key == full+"arm" ||
            key == full+"upperarm" || key == side+"upperarm" || key == "arm"+side || key == "shoulder"+side;
    }
}
