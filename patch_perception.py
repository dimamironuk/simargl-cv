import re
import shutil
import sys
from pathlib import Path

PACKAGE = "com.unity.perception"
PASSES = Path("Runtime/GroundTruth/RenderPasses/CrossPipelinePasses")
USING = "using UnityEngine.Rendering.RendererUtils;"
RENDERER_LIST_ALIAS = "using RendererList = UnityEngine.Rendering.RendererList;"

NEW_DRAW_METHOD = """protected static void DrawRendererList(
            ScriptableRenderContext renderContext, CommandBuffer cmd, RendererList rendererList)
        {
            if (!rendererList.isValid)
                throw new ArgumentException("Invalid renderer list provided to DrawRendererList");

            cmd.DrawRendererList(rendererList);
            renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
        }

        """


def embed(project: Path) -> Path:
    target = project / "Packages" / PACKAGE
    if target.exists():
        return target

    sources = sorted((project / "Library" / "PackageCache").glob(f"{PACKAGE}@0.11.2*"))
    if not sources:
        sys.exit("Perception 0.11.2 was not found in Library/PackageCache")

    shutil.copytree(sources[0], target)
    return target


def add_usings(text: str) -> str:
    if USING in text:
        return text

    return text.replace(
        "using UnityEngine.Rendering;",
        f"using UnityEngine.Rendering;\n{USING}\n{RENDERER_LIST_ALIAS}",
        1,
    )


def patch(file: Path) -> None:
    text = file.read_text(encoding="utf-8-sig").replace("\r\n", "\n")
    text = add_usings(text)
    text = re.sub(r"RendererList\.Create\((\w+)\)", r"renderContext.CreateRendererList(\1)", text)

    if file.name == "GroundTruthCrossPipelinePass.cs":
        text, count = re.subn(
            r"protected static void DrawRendererList\(.*?(?=public abstract void SetupMaterialProperties)",
            lambda _: NEW_DRAW_METHOD,
            text,
            flags=re.S,
        )
        if count != 1:
            sys.exit("DrawRendererList method was not found")

    file.write_text(text, encoding="utf-8")
    print("patched", file.name)


def main() -> None:
    project = Path(sys.argv[1] if len(sys.argv) > 1 else "SimarglSim")
    package = embed(project)

    for name in (
        "GroundTruthCrossPipelinePass.cs",
        "InstanceSegmentationCrossPipelinePass.cs",
        "SemanticSegmentationCrossPipelinePass.cs",
    ):
        patch(package / PASSES / name)


if __name__ == "__main__":
    main()
