import { tr } from "@/lib/i18n";

/** What the diagram library says in tooltips and to screen readers, in the interface language. */
export const flowLabels = () => ({
  "node.a11yDescription.default": tr("Press Enter or Space to select a block, move it with the arrow keys, remove it with Delete, cancel with Escape."),
  "edge.a11yDescription.default": tr("Press Enter or Space to select an arrow, remove it with Delete, cancel with Escape."),
  "controls.ariaLabel": tr("View"),
  "controls.zoomIn.ariaLabel": tr("Zoom in"),
  "controls.zoomOut.ariaLabel": tr("Zoom out"),
  "controls.fitView.ariaLabel": tr("Show everything"),
  "minimap.ariaLabel": tr("Map"),
});
