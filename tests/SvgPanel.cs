using System.IO;
using System.Text;
using LethalTrauma;

internal sealed class SvgPanel : PanelLayout
{
    private readonly StringBuilder svg = new();
    protected override void Box(int x, int y, int w, int h, uint color) =>
        svg.AppendLine($"<rect x='{x}' y='{y}' width='{w}' height='{h}' fill='#{color:X6}'/>");
    protected override void Label(int x, int y, int w, int size, string text, uint color, bool bold=false, bool right=false)
    {
        svg.AppendLine($"<text x='{(right ? x+w : x)}' y='{y + size/2 + 5}' fill='#{color:X6}' " +
            $"dominant-baseline='central' text-anchor='{(right ? "end" : "start")}' font-family='DejaVu Sans Mono, monospace' " +
            $"font-size='{size}' font-weight='{(bold ? 700 : 400)}'>{System.Security.SecurityElement.Escape(text)}</text>");
    }
    public void Save(string path)
    {
        var kit = new MedicalKit(42);
        kit.Replace(2,Supply.Bandage,Supply.Empty);
        var menu = new CaseMenu();
        menu.Show(kit);
        svg.AppendLine("<svg xmlns='http://www.w3.org/2000/svg' width='1650' height='840' viewBox='0 0 1100 560'>");
        Box(0,0,1100,560,0x0B0908);
        var body = new TraumaState();
        body.Hit(Impact.Blow,27,false,20,25,15);
        body.Sever(Limb.LeftLeg);
        body.Equip(kit);
        body.Life.Tick(4.5f,false,false,false,false,false,18,()=>6,1,1);
        Label(45,23,500,17,"[ H ]   СОСТОЯНИЕ СОТРУДНИКА",Muted,true);
        Label(635,23,420,17,"[ M ]   MEDIC BAG",Muted,true);
        svg.AppendLine("<g transform='translate(45,78)'>");
        Full(body,36,false,"J");
        svg.AppendLine("</g><g transform='translate(635,71)'>");
        Grid(kit, menu, "Z", "C", "X", "M");
        svg.AppendLine("</g></svg>");
        File.WriteAllText(path, svg.ToString());
    }
}
