import console from "node:console";
import { posix } from "node:path";
import process from "node:process";
import { json } from "node:stream/consumers";
import { pathToFileURL } from "node:url";

const names = new Set(["AGENTS.md", "CLAUDE.md", "CONTRIBUTING.md", "CODING_STANDARDS.md"]);

function isProtected(file) {
  const segments = posix.normalize(file).split("/");
  return (
    names.has(segments.at(-1)) ||
    segments.some(
      (segment, index) =>
        segment === "docs" && segments[index + 1] === "agents" && index + 2 < segments.length,
    )
  );
}

const prefixes = ["*** Add File: ", "*** Update File: ", "*** Delete File: ", "*** Move to: "];

const editedFiles = {
  claude: (input) => [input.tool_input.file_path],
  codex: (input) =>
    input.tool_input.command.split("\n").flatMap((line) => {
      const prefix = prefixes.find((prefix) => line.startsWith(prefix));
      return prefix ? [line.slice(prefix.length)] : [];
    }),
  antigravity: (input) => [input.toolCall.args.Path],
};

export function denialReason(files) {
  const paths = files.filter(isProtected);
  if (!paths.length) return undefined;
  return (
    "Protected document: " +
    paths.join(", ") +
    ". Leave it as it is, finish the rest of the task, and report what should change and why to the maintainer."
  );
}

export function decide(client, input) {
  const reason = denialReason(editedFiles[client](input));
  if (!reason) return undefined;
  if (client === "antigravity") return { decision: "deny", reason };
  return {
    hookSpecificOutput: {
      hookEventName: "PreToolUse",
      permissionDecision: "deny",
      permissionDecisionReason: reason,
    },
  };
}

if (import.meta.url === pathToFileURL(process.argv[1]).href) {
  const output = decide(process.argv[2], await json(process.stdin));
  if (output) console.log(JSON.stringify(output));
}
