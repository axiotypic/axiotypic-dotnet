// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using Axiotypic.Drawing;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

/// <summary>Compares each gallery figure, and points of each kind, with the SVG bytes from before points could have a color scale.</summary>
/// <remarks>
/// A figure without a color scale must keep its bytes. A change that means to alter the drawing of these figures records the new
/// digests, which the failure lists.
/// </remarks>
public class RecordedSvgTests
{
    private static readonly Dictionary<string, string> _digests = new()
    {
        ["grid"] = "FA43E0600908DAF1E3451B35874BB4A68722FBA031520541939F618721BE0625",
        ["sharedGrid"] = "49ADB6C5FF59BDB792661E4E420142D2F0C690F53C75F04A8C2796491DF6D35F",
        ["utc"] = "389100E369D8402D773D3E219D3337A5376665D7B9B9BA81170C4007D879AADA",
        ["groupedBars"] = "1485FE96239BD712DB482915CBFB859E094C5B9F516B8367AD0E4E6FF472F297",
        ["stackedBars"] = "055F750A3FA138DD04515D8645943F8915E608324AACDD24124482318BEA1079",
        ["step"] = "3E5695FAE09E4A45877F5622EC798640ADE14F746657043BFA3BCCF7C63B35A1",
        ["residuals"] = "439ABFB1A3FC0F28CFFEE4358E56FD300D49AC57E6C8EBCDF1FA07922808C8E2",
        ["quantiles"] = "288EF091EE5DB58AAC12AD0D280C797E93507EDA32C24E7BBEC55C84F38D4B69",
        ["ecdf"] = "7719B9BAAB94F190E8435D85A0A258AC6291583CE54AB0E7260E26BF5EDE5028",
        ["nonlinear"] = "C0CCF05D48C839B90AB075DF92AE01C66EDC780F409BA82AC9E5B7FE6A5822E9",
        ["fit"] = "CEA27B9D963638538D4E1529A235DF3F90D4845108AE874BD0E9C54707EE8355",
        ["stages"] = "18010539B802269A9480B894F79E7D41872E7B4A4DDE6E1E0E78588A91803CFD",
        ["density"] = "0E715EB6EDD5B6336347A92DF03C3612D31870A70CFB1E2B51AE55A53E5B9DF3",
        ["boxes"] = "090F2E36F85BB8942EDFBE4E0B5B0E3B4E35AFE0C73466749E19EAA22A5C694F",
        ["histogram"] = "C80B995E855814B0D3E69694AD651A4591632FB97F534E19F72EFBD99E72D4F3",
        ["countHistogram"] = "FAF6D77FBC4C57AB1E3F48E7E41DBF917564FEB7037CE48EBAC5E1CC9D1A5C1C",
        ["intervals"] = "32AF7973DD938C1A66199979CC6590E672ADEFE9CDC28EFDCC9323C6B95E632B",
        ["ranges"] = "0DAD52FFACFAB1181D8CF7C9D174E2AECFB5E1C8300678993823794C262B722F",
        ["area"] = "0E681EB4BE40E297A57AE384382714C3D24BC0F199EF32CBCCD0ABC8176CF274",
        ["uncertainty"] = "A47192140023BE9EBBEA5137168942B8C29AB45CE9DFF45DC90DE4E2CD789116",
        ["band"] = "02E8869B9C4AE537932C39CBAE71C8DB0BE2ABC8A22DF38487E55D75B2D4ECC4",
        ["precise"] = "4BDAC9D9F2BB10A62DAAA246972EE7AF5382B0812F47F9F69441B8995115D45A",
        ["gap"] = "02FDE62787CC7ACDE6317307C1C71E61D54CF8D0997A1420071752521747E0CD",
        ["records"] = "FD3006D5539AB1D8DBF6A6F7A95BC4D59C9ED9AA545871005A9334CBE6A27034",
        ["empty"] = "4C2A35BACBD3920111EC14EF7649CCE8F611E1373F8C7595D436C47D704CC1DA",
        ["measured"] = "4BC4BF48CF27F0D291143F96221DA15E7A65BD6CA54DC9B278133A8EC42707E9",
        ["frame"] = "3982E8059228A06CC942474E7384871C20106C8B010A5C43992737D77D32943A",
        ["styled"] = "44828CA139DA2E88D87D5C1B4B4A2C6CCDBD8E3AD63272AD3D3CCEB30F744DDA",
        ["shared"] = "1AC4BE13942B94F24BA420C7C22E35BF8B43368FBF31AD566F7E404B1D45A1DE",
        ["points"] = "9BFC3A8976037C0835EFB6DD7804061C551CDEBCDC8A27D1175BA51BF09DCCA7",
        ["points on a dark page"] = "0F17B3EAE92B96BA7797FBB62CBE423BA4249DD0D19722C15073961828C83D37",
        ["titled points"] = "F5B879BCB7A7F6104C5D5CACCB490D454BF031E930B3AE4823C40C9B3245C220",
        ["styled points"] = "E17C2CE534D4DDDDE2A13A5CB28AC4417996D3D5F77318D838BBE93E07B5C9A2",
        ["points in a grid"] = "A82940889B67CED877EEDC0E98EA1348B7CA4782C564DC8A992B23D793971C41",
        ["points with a shared legend"] = "1A480CAC7154E6B16ADE1D20318C7D7203B0AFC7578B493E8CCDA79557EC54CF",
    };

    [Fact]
    public void FiguresWithoutAColorScaleKeepTheirBytes()
    {
        var actual = Figures().ToDictionary(item => item.Name, item => Digest(item.Figure));

        Assert.Equal(_digests.Keys, actual.Keys);
        var changed = actual.Where(item => _digests[item.Key] != item.Value).Select(item => $"[\"{item.Key}\"] = \"{item.Value}\",");
        Assert.True(!changed.Any(), string.Join('\n', changed));
    }

    private static IEnumerable<(string Name, Figure Figure)> Figures()
    {
        yield return ("grid", Gallery.grid());
        yield return ("sharedGrid", Gallery.sharedGrid());
        yield return ("utc", Gallery.utc());
        yield return ("groupedBars", Gallery.groupedBars());
        yield return ("stackedBars", Gallery.stackedBars());
        yield return ("step", Gallery.step());
        yield return ("residuals", Gallery.residuals());
        yield return ("quantiles", Gallery.quantiles());
        yield return ("ecdf", Gallery.ecdf());
        yield return ("nonlinear", Gallery.nonlinear());
        yield return ("fit", Gallery.fit());
        yield return ("stages", Gallery.stages());
        yield return ("density", Gallery.density());
        yield return ("boxes", Gallery.boxes());
        yield return ("histogram", Gallery.histogram());
        yield return ("countHistogram", Gallery.countHistogram());
        yield return ("intervals", Gallery.intervals());
        yield return ("ranges", Gallery.ranges());
        yield return ("area", Gallery.area());
        yield return ("uncertainty", Gallery.uncertainty());
        yield return ("band", Gallery.band());
        yield return ("precise", Gallery.precise());
        yield return ("gap", Gallery.gap());
        yield return ("records", Gallery.records());
        yield return ("empty", Gallery.empty());
        yield return ("measured", Gallery.measured(true));
        yield return ("frame", Gallery.frame());
        yield return ("styled", Gallery.styled());
        yield return ("shared", Gallery.shared());

        // The gallery has no titled points in a panel's own legend, no fixed color or opacity on points and no grid of points.
        var points = Mark.Points(Column.Copy([1.0, 2, double.NaN, 4]), Column.Copy([3, -1, 5, 2]));
        yield return ("points", Figure.Single(Panel.Create(points)));
        yield return ("points on a dark page", Figure.Single(Panel.Create(points)).WithTheme(PlotTheme.Dark));
        yield return ("titled points", Figure.Single(Panel.Create(points.WithTitle("First"), points.WithTitle("Second"))));
        yield return ("styled points", Figure.Single(Panel.Create(points.WithColor(new Rgba32(10, 120, 200, 255)).WithOpacity(0.5))));
        yield return ("points in a grid", Figure.Grid(1, 2, Panel.Create(points), Panel.Create(points)).WithSharedX().WithSharedY());
        yield return ("points with a shared legend",
            Figure.Grid(1, 2, Panel.Create(points.WithTitle("First")), Panel.Create(points.WithTitle("First"))).WithSharedLegend());
    }

    private static string Digest(Figure figure)
    {
        using var output = new MemoryStream();
        figure.WriteSvg(output);
        return Convert.ToHexString(SHA256.HashData(output.ToArray()));
    }
}
