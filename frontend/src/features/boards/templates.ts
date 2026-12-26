import { msg, tr } from "@/lib/i18n";
import type { BlockTone, BoardData, BoardEdge, BoardNode } from "@/services/boards.service";

export interface BoardTemplate {
  key: string;
  name: string;
  hint: string;
  data: () => BoardData;
}

/** Builds a template from rows of blocks: [label, tone, x, y]; arrows by index. The texts are in the language of the interface at that moment. */
function build(blocks: [string, BlockTone, number, number][], arrows: [number, number, string?][]): BoardData {
  const nodes: BoardNode[] = blocks.map(([label, tone, x, y], i) => ({ id: `t${i}`, position: { x, y }, data: { label: tr(label), tone } }));
  const edges: BoardEdge[] = arrows.map(([a, b, label], i) => ({ id: `te${i}`, source: `t${a}`, target: `t${b}`, ...(label ? { label: tr(label) } : {}) }));
  return { nodes, edges };
}

/**
 * Starting diagrams for a business review. The texts are guesses to check with the owner, not facts:
 * the problem blocks are questions for the conversation.
 */
export const TEMPLATES: BoardTemplate[] = [
  {
    key: "blank",
    name: msg("Blank"),
    hint: msg("An empty board"),
    data: () => ({ nodes: [], edges: [] }),
  },
  {
    key: "journey",
    name: msg("Customer journey"),
    hint: msg("How a client finds the business, comes, pays and returns — and where they are lost"),
    data: () => build(
      [
        [msg("Looks: Google, social networks, friends"), "plain", 0, 120],
        [msg("Calls or writes"), "plain", 260, 120],
        [msg("No answer — goes to competitors?"), "problem", 260, 280],
        [msg("Books / orders"), "plain", 520, 120],
        [msg("A reminder before the visit?"), "question", 520, 280],
        [msg("Comes, gets the service"), "plain", 780, 120],
        [msg("Pays"), "plain", 1040, 120],
        [msg("Comes back? Who reminds them?"), "question", 1040, 280],
        [msg("Customer journey (guesses — check with the owner)"), "title", 0, 0],
      ],
      [[0, 1], [1, 2, msg("busy, no answer")], [1, 3, msg("answered")], [3, 4], [4, 5], [5, 6], [6, 7]],
    ),
  },
  {
    key: "asis",
    name: msg("As is → to be"),
    hint: msg("The process today and how it should work"),
    data: () => build(
      [
        [msg("As it is now"), "title", 0, 0],
        [msg("Step 1"), "plain", 0, 90],
        [msg("Step 2 (by hand?)"), "plain", 0, 200],
        [msg("Where is time lost?"), "problem", 0, 310],
        [msg("As it should be"), "title", 380, 0],
        [msg("Step 1"), "plain", 380, 90],
        [msg("Step 2 automatic"), "idea", 380, 200],
        [msg("What we save: hours, shekels a month"), "question", 380, 310],
      ],
      [[1, 2], [2, 3], [5, 6], [6, 7], [3, 6, msg("solution")]],
    ),
  },
  {
    key: "money",
    name: msg("Money flow"),
    hint: msg("Where the money comes from and where it goes"),
    data: () => build(
      [
        [msg("Where the money comes from"), "title", 0, 0],
        [msg("Clients: services"), "plain", 0, 90],
        [msg("Clients: goods"), "plain", 0, 190],
        [msg("Income a month ?"), "question", 300, 140],
        [msg("Where it goes"), "title", 600, 0],
        [msg("Rent"), "plain", 600, 70],
        [msg("Salaries"), "plain", 600, 140],
        [msg("Materials / purchases"), "plain", 600, 210],
        [msg("Ads and software"), "plain", 600, 280],
        [msg("Where does money leak?"), "problem", 300, 300],
      ],
      [[1, 3], [2, 3], [3, 5], [3, 6], [3, 7], [3, 8]],
    ),
  },
  {
    key: "swot",
    name: msg("Strengths and weaknesses"),
    hint: msg("What is strong, what is weak, chances and risks"),
    data: () => build(
      [
        [msg("Strengths"), "title", 0, 0],
        ["…", "idea", 0, 80],
        [msg("Weaknesses"), "title", 340, 0],
        ["…", "problem", 340, 80],
        [msg("Opportunities"), "title", 0, 220],
        ["…", "idea", 0, 300],
        [msg("Risks"), "title", 340, 220],
        ["…", "question", 340, 300],
      ],
      [],
    ),
  },
];
