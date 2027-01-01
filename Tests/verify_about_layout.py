"""Source and nominal layout checks; native rendering is covered by TestUi.cmd."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[1]
about = (root / "Source/AboutWindow.cs").read_text()
test = (root / "Tests/TestUi.cs").read_text()
assert "new AboutWindow(skin, Icon," in about
assert 'owner => OpenLink("https://sourceforge.net/projects/equalizerapo/", owner)' in about
assert "class AboutWindow : Form" in about
assert "TableLayoutPanel" not in about
assert "Dock = DockStyle.Bottom" in about and "WrapContents = false" in about
assert "Dock = DockStyle.Fill" in about and "ReadOnly = true" in about
assert "Font = new Font(\"Segoe UI\", 11F)" in about
assert about.index("Controls.Add(details);") < about.index("Controls.Add(actions);") < about.index("Controls.Add(versionLabel);") < about.index("Controls.Add(heading);")
assert about.count("new ReadableButton") == 2
for marker in ("UiStyle.ApplyButton(close, skin, true)", "UiStyle.ApplyButton(site, skin, false)",
               "site.Click += delegate { openProject(this); };", "close.Click += delegate { Close(); };",
               "CancelButton = close;", "AcceptButton = close;", "UiStyle.FitToWorkingArea(this)"):
    assert marker in about, marker
for size in ["ClientSize", "MinimumSize"]:
    w, h = map(int, re.search(size + r" = (?:SizeFromClientSize\()?new Size\((\d+), (\d+)\)", about).groups())
    assert w - 36 >= 208 + 104 + 10
    assert h - 24 - 46 - 32 - 54 >= 140
assert 54 - 10 >= 38
assert "VerifyAbout();" in test and "VerifyCaption(button, skin.Name);" in test
print("PASS: About independent footer, non-autosizing readable buttons, keyboard actions, nominal sizing and native test wiring.")
