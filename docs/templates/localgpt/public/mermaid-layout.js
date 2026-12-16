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

    // Keep labels readable by default. Allow an overview when a diagram needs
    // more space than the article, including inside the app's Help iframe.
    function addSizingControl(element, index) {
      const control = document.createElement("button");
      control.type = "button";
      control.className = "localgpt-diagram-size";
      control.hidden = true;
      element.id ||= `localgpt-diagram-${index}`;
      control.setAttribute("aria-controls", element.id);
      control.textContent = "Fit full diagram";
      control.addEventListener("click", () => {
        const fit = element.classList.toggle("diagram-fit");
        control.textContent = fit ? "Read at full size" : "Fit full diagram";
        element.tabIndex = fit ? -1 : 0;
        element.scrollLeft = 0;
      });
      element.before(control);
      function updateSize() {
        const svg = element.querySelector(":scope > svg");
        if (!svg) return;
        const style = getComputedStyle(element);
        const width = element.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
        // A small reduction can avoid a scrollbar without making 16px text tiny.
        const wide = svg.viewBox.baseVal.width * .8 > width;
        element.classList.toggle("diagram-auto-fit", !wide);
        control.hidden = !wide;
        element.tabIndex = wide && !element.classList.contains("diagram-fit") ? 0 : -1;
      }
      const sizes = new ResizeObserver(updateSize);
      sizes.observe(element);
      return updateSize;
    }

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
            // SVG text keeps each line at its measured baseline even when DocFX
            // applies paragraph styles or the diagram moves into the print book.
            htmlLabels: false,
            flowchart: { htmlLabels: false, useMaxWidth: false, wrappingWidth: 215, padding: 10, nodeSpacing: 20, rankSpacing: 38 },
            sequence: { useMaxWidth: false, wrap: true },
            state: { useMaxWidth: false },
            class: { useMaxWidth: false }
          });
          for (const [index, diagram] of diagrams.entries()) {
            const { element, source } = diagram;
            if (theme !== currentTheme()) break;
            if (element.dataset.docsMermaidTheme === theme) continue;
            try {
              const { svg, bindFunctions } = await mermaid.render(`docs-diagram-${index}-r${revision}`, source);
              if (theme !== currentTheme()) break;
              const scrollLeft = element.scrollLeft;
              element.innerHTML = svg;
              bindFunctions?.(element);
              // ResizeObserver runs later and a replacement SVG may not resize its container.
              diagram.updateSize ??= addSizingControl(element, index);
              diagram.updateSize();
              element.scrollLeft = scrollLeft;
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
