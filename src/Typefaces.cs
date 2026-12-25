using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
namespace AirPulse;

internal static class Typefaces
{
    // Text lives on transparent WPF surfaces. Use grayscale coverage rather
    // than RGB subpixels, and retain fractional advances through the final
    // DPI/zoom transform. Hint the glyphs at their actual output resolution.
    internal static void Configure(FrameworkElement root){
        TextOptions.SetTextFormattingMode(root,TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(root,TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(root,TextHintingMode.Fixed);
    }

    internal const string Default="System default";
    static readonly Lazy<string[]> installed=new(()=> new[]{Default}.Concat(Fonts.SystemFontFamilies
        .Select(f=>f.Source).Where(n=>n.Length>0&&n.Length<=128&&n.IndexOfAny(new[]{',','"','\\','#'})<0&&!n.Any(char.IsControl))
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase)).ToArray());
    internal static string[] Names=>installed.Value;
    internal static int Index(string name)=>name==Default?0:Math.Max(0,Array.FindIndex(Names,n=>n.Equals(name,StringComparison.OrdinalIgnoreCase)));
    internal static string Name(int index)=>index>0&&index<Names.Length?Names[index]:Default;
    static readonly Dictionary<int,FontFamily> cache=new();
    internal static FontFamily Family(int index){
        if(!cache.TryGetValue(index,out var font))
            cache[index]=font=new FontFamily(index==0?"Segoe UI Variable Text, Segoe UI":Name(index)+", Segoe UI");
        return font;
    }
}
