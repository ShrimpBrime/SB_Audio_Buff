"""Check palette names, stable default and foreground/background contrast.
This is a source-level color check, not a native Windows rendering test."""
import re
from pathlib import Path

source=(Path(__file__).resolve().parents[1]/'Source/Skin.cs').read_text()
palettes=re.findall(r'new Skin\("([^"]+)",\s*([^\n]+?)\)',source)
assert [name for name,_ in palettes]==['Graphite','Gold Amber','Red','Chrome Cyan','Chrome Magenta','Chrome Lime','Slate','Warm Stone']
assert len({name.casefold() for name,_ in palettes})==8

def lum(rgb):
    comps=[((rgb>>s)&255)/255 for s in (16,8,0)]
    lin=[v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4 for v in comps]
    return sum(x*y for x,y in zip(lin,(.2126,.7152,.0722)))

def ratio(a,b):
    a,b=sorted((lum(a),lum(b)))
    return (b+.05)/(a+.05)

for name,values in palettes:
    window,panel,plot,text,muted,accent,border,spectrum=[int(x.strip(),16) for x in values.split(',')]
    assert len({window,panel,plot,border})==4, name
    assert len({text,muted,accent})==3, name
    ratios=[ratio(f,b) for f in (text,muted,accent) for b in (window,panel,plot)]
    ratios.append(ratio(window,accent)) # primary action captions or dropdown selection
    assert min(ratios)>=4.5,(name,min(ratios))
    assert ratio(spectrum,plot)>=4.5,(name,'spectrum')
    print(f'{name:16s} min text contrast {min(ratios):.2f}:1, spectrum {ratio(spectrum,plot):.2f}:1')
print('PASS: all eight palettes retain readable normal/muted/active text and spectrum colors.')
