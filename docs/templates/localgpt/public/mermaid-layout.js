const loader = document.querySelector("script[data-docs-mermaid]");
const diagrams = [...document.querySelectorAll("[data-docs-mermaid-source]")];

if (diagrams.length) {
  try {
    const { default: mermaid } = await import(new URL(loader.dataset.docsMermaid, loader.src));
    await document.fonts.ready;
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: "strict",
      theme: document.documentElement.dataset.bsTheme === "dark" ? "dark" : "default",
      htmlLabels: true,
      flowchart: { htmlLabels: true, useMaxWidth: false, wrappingWidth: 215, padding: 15 }
    });

    for (const [index, diagram] of diagrams.entries()) {
      try {
        // Retain the original text until the whole diagram, including every label, is ready.
        const source = diagram.textContent.trim();
        const { svg, bindFunctions } = await mermaid.render(`docs-diagram-${index}`, source);
        diagram.innerHTML = svg;
        bindFunctions?.(diagram);
        diagram.dataset.docsMermaidRendered = "true";
      } catch (error) {
        console.error("Documentation Mermaid diagram could not render", error);
      }
    }
  } catch (error) {
    console.error("Documentation Mermaid renderer could not load", error);
  }
}
