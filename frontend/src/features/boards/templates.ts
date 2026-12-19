import type { BlockTone, BoardData, BoardEdge, BoardNode } from "@/services/boards.service";

export interface BoardTemplate {
  key: string;
  name: string;
  hint: string;
  data: () => BoardData;
}

/** Builds a template from rows of blocks: [label, tone, x, y]; arrows by index. */
function build(blocks: [string, BlockTone, number, number][], arrows: [number, number, string?][]): BoardData {
  const nodes: BoardNode[] = blocks.map(([label, tone, x, y], i) => ({ id: `t${i}`, position: { x, y }, data: { label, tone } }));
  const edges: BoardEdge[] = arrows.map(([a, b, label], i) => ({ id: `te${i}`, source: `t${a}`, target: `t${b}`, ...(label ? { label } : {}) }));
  return { nodes, edges };
}

/**
 * Starting diagrams for a business review. The texts are guesses to check with the owner, not facts:
 * the problem blocks are questions for the conversation.
 */
export const TEMPLATES: BoardTemplate[] = [
  {
    key: "blank",
    name: "Blank",
    hint: "An empty board",
    data: () => ({ nodes: [], edges: [] }),
  },
  {
    key: "journey",
    name: "Customer journey",
    hint: "How a client finds the business, comes, pays and returns — and where they are lost",
    data: () => build(
      [
        ["Ищет: Google, соцсети, знакомые", "plain", 0, 120],
        ["Звонит или пишет", "plain", 260, 120],
        ["Не ответили — уходит к конкурентам?", "problem", 260, 280],
        ["Записывается / заказывает", "plain", 520, 120],
        ["Напоминание перед визитом?", "question", 520, 280],
        ["Приходит, получает услугу", "plain", 780, 120],
        ["Платит", "plain", 1040, 120],
        ["Возвращается? Кто ему напоминает?", "question", 1040, 280],
        ["Путь клиента (догадки — проверить с владельцем)", "title", 0, 0],
      ],
      [[0, 1], [1, 2, "занято, нет ответа"], [1, 3, "ответили"], [3, 4], [4, 5], [5, 6], [6, 7]],
    ),
  },
  {
    key: "asis",
    name: "As is → to be",
    hint: "The process today and how it should work",
    data: () => build(
      [
        ["Как сейчас", "title", 0, 0],
        ["Шаг 1", "plain", 0, 90],
        ["Шаг 2 (вручную?)", "plain", 0, 200],
        ["Где теряется время?", "problem", 0, 310],
        ["Как надо", "title", 380, 0],
        ["Шаг 1", "plain", 380, 90],
        ["Шаг 2 автоматически", "idea", 380, 200],
        ["Что экономим: часы, шекели в месяц", "question", 380, 310],
      ],
      [[1, 2], [2, 3], [5, 6], [6, 7], [3, 6, "решение"]],
    ),
  },
  {
    key: "money",
    name: "Money flow",
    hint: "Where the money comes from and where it goes",
    data: () => build(
      [
        ["Откуда деньги", "title", 0, 0],
        ["Клиенты: услуги", "plain", 0, 90],
        ["Клиенты: товары", "plain", 0, 190],
        ["Доход в месяц ?", "question", 300, 140],
        ["Куда уходят", "title", 600, 0],
        ["Аренда", "plain", 600, 70],
        ["Зарплаты", "plain", 600, 140],
        ["Материалы / закупки", "plain", 600, 210],
        ["Реклама и программы", "plain", 600, 280],
        ["Где утекают деньги?", "problem", 300, 300],
      ],
      [[1, 3], [2, 3], [3, 5], [3, 6], [3, 7], [3, 8]],
    ),
  },
  {
    key: "swot",
    name: "Strengths and weaknesses",
    hint: "What is strong, what is weak, chances and risks",
    data: () => build(
      [
        ["Сильные стороны", "title", 0, 0],
        ["…", "idea", 0, 80],
        ["Слабые стороны", "title", 340, 0],
        ["…", "problem", 340, 80],
        ["Возможности", "title", 0, 220],
        ["…", "idea", 0, 300],
        ["Риски", "title", 340, 220],
        ["…", "question", 340, 300],
      ],
      [],
    ),
  },
];
