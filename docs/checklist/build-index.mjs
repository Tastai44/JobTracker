// Regenerates the generated parts of docs/checklist/README.md from the six part files:
// the progress summary and the master checklist. Run after ticking tasks:
//   node docs/checklist/build-index.mjs
import { readFileSync, writeFileSync, readdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const dir = dirname(fileURLToPath(import.meta.url));
const parts = readdirSync(dir).filter((f) => /^0\d-.*\.md$/.test(f)).sort();

const phaseOf = {}; // task id -> phase heading
const tasks = [];
for (const file of parts) {
  let phase = "", current = null;
  for (const line of readFileSync(join(dir, file), "utf8").split(/\r?\n/)) {
    const ph = /^## (Phase \d+: .+|[A-H]\. .+)$/.exec(line);
    if (ph) { phase = ph[1]; continue; }
    const t = /^#### \[( |x)\] ([A-Z]+-\d+): (.+)$/.exec(line);
    if (t) { current = { done: t[1] === "x", id: t[2], title: t[3], file, phase }; tasks.push(current); continue; }
    const p = /\*\*Priority:\*\* (\w+) · \*\*Difficulty:\*\* (\w+) · \*\*Scope:\*\* (.+)$/.exec(line);
    if (p && current) Object.assign(current, { priority: p[1], difficulty: p[2], scope: p[3] });
  }
}
for (const t of tasks) if (!t.priority) throw new Error(`${t.id} has no priority line`);

// Effort model for an intermediate developer, including tests and docs for the task.
const hours = { Easy: 2, Medium: 5, Hard: 10 };
const sum = (list) => list.reduce((h, t) => h + hours[t.difficulty], 0);
const count = (f) => tasks.filter(f).length;
const isMvp = (t) => t.scope.startsWith("MVP");
const open = tasks.filter((t) => !t.done);

const summary = `| Measure | Count |
|---|---|
| Phases | 13 (0–12) |
| Features (modules A–K in the brief) | 11 |
| Task groups (ID prefixes) | ${new Set(tasks.map((t) => t.id.split("-")[0])).size} |
| **Total tasks** | **${tasks.length}** |
| Done in this repository | ${count((t) => t.done)} |
| Open | ${open.length} |
| Critical tasks | ${count((t) => t.priority === "Critical")} (open: ${count((t) => t.priority === "Critical" && !t.done)}) |
| MVP tasks | ${count(isMvp)} (open: ${count((t) => isMvp(t) && !t.done)}) |
| Optional tasks | ${count((t) => !isMvp(t))} (open: ${count((t) => !isMvp(t) && !t.done)}) |

**Estimated time** (model: Easy 2 h, Medium 5 h, Hard 10 h, including tests and docs):

| Scope | Hours | At ~10 h/week (part-time) |
|---|---|---|
| Whole project from scratch | ~${sum(tasks)} h | ~${Math.round(sum(tasks) / 10)} weeks |
| Remaining MVP work in this repo | ~${sum(open.filter(isMvp))} h | ~${Math.round(sum(open.filter(isMvp)) / 10)} weeks |
| Remaining optional work | ~${sum(open.filter((t) => !isMvp(t)))} h | ~${Math.round(sum(open.filter((t) => !isMvp(t))) / 10)} weeks |

Add time for waiting on accounts, DNS and certificates (DEP-011/012), which isn't coding time.`;

// GitHub's heading slug: lower-case, drop everything but word characters, hyphens and spaces, spaces to hyphens.
const slug = (heading) => heading.toLowerCase().replace(/[^\w\- ]/g, "").replace(/ /g, "-");
const link = (t) => `[${t.id}](${t.file}#${slug(`[${t.done ? "x" : " "}] ${t.id}: ${t.title}`)})`;
let master = "", lastPhase = "";
for (const t of tasks) {
  if (t.phase !== lastPhase) {
    master += `\n**${t.phase}**\n\n| | Task | Title | Priority | Difficulty | Scope |\n|---|---|---|---|---|---|\n`;
    lastPhase = t.phase;
  }
  master += `| ${t.done ? "[x]" : "[ ]"} | ${link(t)} | ${t.title} | ${t.priority} | ${t.difficulty} | ${t.scope.split(" ")[0]} |\n`;
}

const listOpen = (filter) => tasks.filter(filter).map((t) =>
  `- [ ] ${link(t)} ${t.title} (${t.priority}, ${t.difficulty})`).join("\n");

const readmePath = join(dir, "README.md");
let readme = readFileSync(readmePath, "utf8");
const replace = (name, content) => {
  const re = new RegExp(`(<!-- ${name}:start -->)[\\s\\S]*?(<!-- ${name}:end -->)`);
  if (!re.test(readme)) throw new Error("marker missing: " + name);
  readme = readme.replace(re, `$1\n${content.trim()}\n$2`);
};
replace("summary", summary);
replace("master", master);
replace("mvp-open", listOpen((t) => isMvp(t) && !t.done));
replace("optional", tasks.filter((t) => !isMvp(t)).map((t) =>
  `- ${t.done ? "[x]" : "[ ]"} ${link(t)} ${t.title} (${t.priority}, ${t.difficulty})`).join("\n"));
writeFileSync(readmePath, readme);
console.log(`index updated: ${tasks.length} tasks, ${open.length} open`);
