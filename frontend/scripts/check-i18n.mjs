// Finds texts without a Russian or Hebrew translation: npm run i18n
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import ts from "typescript";

const root = join(import.meta.dirname, "..", "src");
const parse = (file) => ts.createSourceFile(file, readFileSync(file, "utf8"), ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX);
const visit = (node, see) => { see(node); node.forEachChild((child) => visit(child, see)); };

/** text → where it is used */
const texts = new Map();
const add = (text, where) => { if (!texts.has(text)) texts.set(text, where); };

for (const entry of readdirSync(root, { recursive: true })) {
  if (!/\.tsx?$/.test(entry)) continue;
  const source = parse(join(root, entry));
  visit(source, (node) => {
    const where = () => `${entry}:${source.getLineAndCharacterOfPosition(node.getStart()).line + 1}`;
    if (ts.isCallExpression(node) && /^(tr|msg|trNodes)$/.test(node.expression.getText()) && node.arguments[0] && ts.isStringLiteralLike(node.arguments[0])) add(node.arguments[0].text, where());
    if (ts.isJsxAttribute(node) && node.name.getText() === "title" && node.parent.parent.tagName.getText() === "Header" && node.initializer && ts.isStringLiteral(node.initializer)) add(node.initializer.text, where());
  });
}
visit(parse(join(root, "i18n", "server.ts")), (node) => { if (ts.isStringLiteral(node)) add(node.text, "i18n/server.ts"); });

if (process.argv.includes("--list")) {
  for (const [text, where] of texts) console.log(`${where}\t${JSON.stringify(text)}`);
  process.exit();
}

const names = (text) => [...new Set(text.match(/\{\w+\}/g) ?? [])].sort().join();
const FORMS = { ru: [1, 3], he: [1, 2] };
let problems = 0;
for (const lang of ["ru", "he"]) {
  const dict = new Map();
  const say = (text, problem) => { problems++; console.log(`${lang}: ${problem}: ${JSON.stringify(text)} (${texts.get(text) ?? "dictionary"})`); };
  visit(parse(join(root, "i18n", `${lang}.ts`)), (node) => {
    if (!ts.isPropertyAssignment(node)) return;
    if (dict.has(node.name.text)) say(node.name.text, "translated twice");
    dict.set(node.name.text, node.initializer.text);
  });
  for (const text of texts.keys()) if (!dict.has(text)) say(text, "no translation");
  for (const [text, translation] of dict) {
    if (!texts.has(text)) say(text, "not used any more");
    const forms = translation.split("|");
    if (!FORMS[lang].includes(forms.length)) say(text, "wrong number of plural forms");
    if (text.includes("|") && forms.length === 1 && /\{n\}/.test(translation) && lang === "ru") say(text, "needs plural forms");
    // "1 day" may be written without its number
    if (names(forms.at(-1)) !== names(text)) say(text, "other {values} than in English");
  }
}
console.log(problems ? `${problems} problems` : `${texts.size} texts, all translated into Russian and Hebrew`);
process.exit(problems ? 1 : 0);
