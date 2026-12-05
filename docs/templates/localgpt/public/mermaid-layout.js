const loader = document.querySelector("script[data-docs-mermaid]");
const diagrams = Array.from(document.querySelectorAll("[data-docs-mermaid-source]"),
  element => ({ element, source: element.textContent.trim() }));

if (diagrams.length) {
  try {
    const { default: mermaid } = await import(new URL(loader.dataset.docsMermaid, loader.src));
    await document.fonts.ready;
    const root = document.documentElement;
    const currentTheme = () => root.dataset.bsTheme === "dark" ? "dark" : "light";
    let rendering = false;
    let renderedTheme;
    let revision = 0;

    async function renderTheme() {
      if (rendering) return;
      rendering = true;
      try {
        // Mermaid holds global configuration, so a palette change waits for the current render.
        while (renderedTheme !== currentTheme()) {
          const theme = currentTheme();
          revision += 1;
          mermaid.initialize({
            startOnLoad: false,
            securityLevel: "strict",
            theme: theme === "dark" ? "dark" : "default",
            htmlLabels: true,
            flowchart: { htmlLabels: true, useMaxWidth: false, wrappingWidth: 215, padding: 15 }
          });
          for (const [index, { element, source }] of diagrams.entries()) {
            if (theme !== currentTheme()) break;
            if (element.dataset.docsMermaidTheme === theme) continue;
            try {
              const { svg, bindFunctions } = await mermaid.render(`docs-diagram-${index}-r${revision}`, source);
              if (theme !== currentTheme()) break;
              const scrollLeft = element.scrollLeft;
              element.innerHTML = svg;
              element.scrollLeft = scrollLeft;
              bindFunctions?.(element);
              element.dataset.docsMermaidTheme = theme;
              element.dataset.docsMermaidRendered = "true";
            } catch (error) {
              console.error("Documentation Mermaid diagram could not render", error);
            }
          }
          renderedTheme = theme;
        }
      } catch (error) {
        console.error("Documentation Mermaid palette could not render", error);
      } finally {
        rendering = false;
      }
    }

    const observer = new MutationObserver(renderTheme);
    observer.observe(root, { attributes: true, attributeFilter: ["data-bs-theme"] });
    await renderTheme();
  } catch (error) {
    console.error("Documentation Mermaid renderer could not load", error);
  }
}
