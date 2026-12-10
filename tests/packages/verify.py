"""Install the built NuGets in an isolated consumer and exercise both target frameworks."""
from pathlib import Path
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile

feed = Path(sys.argv[1]).resolve()
repo = Path(__file__).resolve().parents[2]
expected = {p.stem for p in (repo / "src").glob("*/*.csproj")}
with tempfile.TemporaryDirectory(prefix="sharpmail-consumer-") as folder:
    work = Path(folder)
    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    props = ET.SubElement(project, "PropertyGroup")
    for name, value in {"TargetFrameworks": "net10.0;net11.0", "OutputType": "Exe",
                        "ImplicitUsings": "enable", "Nullable": "enable",
                        "TreatWarningsAsErrors": "true", "NuGetAuditMode": "all"}.items():
        ET.SubElement(props, name).text = value
    refs = ET.SubElement(project, "ItemGroup")
    seen = set()
    for package in sorted(feed.glob("*.nupkg")):
        with zipfile.ZipFile(package) as archive:
            names = archive.namelist()
            spec = ET.fromstring(archive.read(next(n for n in names if n.endswith(".nuspec"))))
            name = spec.findtext(".//{*}metadata/{*}id")
            version = spec.findtext(".//{*}metadata/{*}version")
            required = {"README.md"} | {f"lib/{tfm}/{name}.{ext}" for tfm in ("net10.0", "net11.0") for ext in ("dll", "xml")}
            if name == "SharpMail.Templates.Sql":
                required.add("content/Schema/SqlServer.sql")
            if required.difference(names) or not package.with_suffix(".snupkg").exists():
                raise ValueError(f"Incomplete package {package.name}, missing assets {required.difference(names)}")
            ET.SubElement(refs, "PackageReference", Include=name, Version=version)
            seen.add(name)
    if seen != expected:
        raise ValueError(f"Package inventory differs: {seen.symmetric_difference(expected)}")
    ET.ElementTree(project).write(work / "Consumer.csproj")
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    mapping = ET.SubElement(config, "packageSourceMapping")
    for key, url, pattern in [("built", str(feed), "SharpMail.*"), ("public", "https://api.nuget.org/v3/index.json", "*")]:
        ET.SubElement(sources, "add", key=key, value=url)
        ET.SubElement(ET.SubElement(mapping, "packageSource", key=key), "package", pattern=pattern)
    ET.ElementTree(config).write(work / "NuGet.Config")
    (work / "Program.cs").write_text("""
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Templates.Models;
var result = await new LiquidEmailRenderer().RenderAsync(
    new EmailTemplate("Receipt", null, "Order {{ number }}"), new Dictionary<string, object?> { ["number"] = 42 });
if (result.TextBody != "Order 42") throw new InvalidOperationException("Liquid render mismatch");
""")
    subprocess.run(["dotnet", "restore", "--packages", str(work / "cache")], cwd=work, check=True)
    for target in ["net10.0", "net11.0"]:
        subprocess.run(["dotnet", "run", "-c", "Release", "--no-restore", "-f", target], cwd=work, check=True)
