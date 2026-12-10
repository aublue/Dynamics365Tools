// SPDX-License-Identifier: AGPL-3.0-only
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { deployEnvironments, lintCompositeAction, lintWorkflow } from "../src/workflows.ts";

const root = join(
  import.meta.dirname,
  "..",
  "..",
  "..",
  "templates",
  "dataverse-project",
  ".github",
);
const read = (path: string): Promise<string> => readFile(join(root, path), "utf8");
const SHA = "a".repeat(40);

const workflow = (job: string): string =>
  `on: push\npermissions: {}\njobs:\n  j:\n    runs-on: ubuntu-latest\n    permissions:\n      contents: read\n${job}`;
const lint = (content: string): string[] => lintWorkflow("w.yml", content);
const ok = `    steps:\n      - uses: a/b@${SHA}\n      - run: echo hi\n`;

describe("template workflows", () => {
  it.each(["workflows/ci.yml", "workflows/release.yml"])("%s passes the lint", async (path) => {
    expect(lintWorkflow(path, await read(path))).toEqual([]);
  });

  it("the setup action passes the lint", async () => {
    expect(lintCompositeAction("setup", await read("actions/setup/action.yml"))).toEqual([]);
  });

  it("the release deploys to test, then production, through environments", async () => {
    expect(deployEnvironments(await read("workflows/release.yml"))).toEqual(["test", "production"]);
  });
});

describe("lintWorkflow", () => {
  const P = "w.yml: job j";

  it("accepts a compliant workflow", () => {
    expect(lint(workflow(ok))).toEqual([]);
    expect(lint(workflow(ok).replace("on: push", "on: [push]"))).toEqual([]);
    expect(lint(workflow(ok).replace("on: push", "on:\n  push:"))).toEqual([]);
  });

  it("rejects unpinned actions, but not local ones", () => {
    expect(lint(workflow("    steps:\n      - uses: a/b@v4\n"))).toEqual([
      `${P} step 1: "a/b@v4" is not pinned by a 40-hex SHA`,
    ]);
    expect(
      lint(workflow(`    steps:\n      - run: x\n      - uses: a/b@${SHA.slice(1)}\n`)),
    ).toEqual([`${P} step 2: "a/b@${SHA.slice(1)}" is not pinned by a 40-hex SHA`]);
    expect(lint(workflow("    steps:\n      - uses: ./.github/actions/setup\n"))).toEqual([]);
  });

  it("requires persist-credentials: false on checkout", () => {
    const bad = `    steps:\n      - uses: actions/checkout@${SHA}\n`;
    expect(lint(workflow(bad))).toEqual([
      `${P} step 1: checkout must set persist-credentials: false`,
    ]);
    expect(lint(workflow(bad + "        with:\n          persist-credentials: false\n"))).toEqual(
      [],
    );
  });

  it("rejects pull_request_target", () => {
    const message = ["w.yml: pull_request_target is not allowed"];
    expect(lint(workflow(ok).replace("on: push", "on:\n  pull_request_target:"))).toEqual(message);
    expect(lint(workflow(ok).replace("on: push", "on: pull_request_target"))).toEqual(message);
  });

  it("rejects missing or broad permissions", () => {
    expect(lint(workflow(ok).replace("permissions: {}\n", ""))).toEqual([
      "w.yml: top-level permissions must be set",
    ]);
    expect(lint(workflow(ok).replace("permissions: {}", "permissions: write-all"))).toEqual([
      'w.yml: permissions must be an explicit map, not "write-all"',
    ]);
    expect(lint(workflow(ok).replace("contents: read", "contents: write"))).toEqual([
      `${P}: permission contents: write is not allowed here`,
    ]);
    expect(lint(workflow(ok).replace("    permissions:\n      contents: read\n", ""))).toEqual([
      `${P}: permissions must be set on the job`,
    ]);
    expect(lint(workflow(ok).replace("contents: read", "id-token: write"))).toEqual([
      `${P}: permission id-token: write is not allowed here`,
    ]);
    expect(lint(workflow(ok).replace("contents: read", "contents: none"))).toEqual([]);
  });

  it("allows id-token: write only on environment jobs", () => {
    const job = ok.replace("    steps", "    environment: test\n    steps");
    expect(lint(workflow(job).replace("contents: read", "id-token: write"))).toEqual([]);
    expect(lint(workflow(job).replace("contents: read", "contents: write"))).toHaveLength(1);
  });

  it("rejects secrets, expressions in scripts and echoed sensitive values", () => {
    expect(
      lint(workflow(ok + "      - run: x\n        env:\n          A: ${{ secrets.A }}\n")),
    ).toEqual(["w.yml: secrets are not used; authenticate with federated credentials"]);
    expect(lint(workflow(ok + "      - run: echo ${{ github.ref }}\n"))).toEqual([
      `${P} step 3: expressions in run scripts allow injection; pass them through env`,
    ]);
    expect(lint(workflow(ok + '      - run: echo "$TOKEN"\n'))).toEqual([
      `${P} step 3: a script line may print a secret: echo "$TOKEN"`,
    ]);
    expect(lint(workflow(ok + '      - run: echo "x=1" >> "$GITHUB_OUTPUT"\n'))).toEqual([]);
    expect(lint(workflow(ok + '      - run: echo "$TOKEN" >> "$GITHUB_PATH"\n'))).toEqual([]);
    expect(lint(workflow(ok + "      - run: set -x; password\n"))).toEqual([
      `${P} step 3: a script line may print a secret: set -x; password`,
    ]);
    expect(lint(workflow(ok + "      - run: printf password\n"))).toHaveLength(1);
    expect(lint(workflow(ok + "      - run: use password here\n"))).toEqual([]);
    expect(lint(workflow(ok + "      - run: echo fine\n"))).toEqual([]);
  });

  it("requires an environment and a dependency for deploy jobs", () => {
    const deploy = ok + "      - run: dvt solution deploy x.zip\n";
    expect(lint(workflow(deploy))).toEqual([
      `${P}: a deploy job needs a GitHub Environment (required reviewers)`,
      `${P}: a deploy job must depend on the build job`,
    ]);
    const withEnv = deploy.replace(
      "    steps",
      "    environment: test\n    needs: build\n    steps",
    );
    expect(lint(workflow(withEnv))).toEqual([]);
    expect(lint(workflow(withEnv.replace("    needs: build\n", "")))).toEqual([
      `${P}: a deploy job must depend on the build job`,
    ]);
    expect(lint(workflow(withEnv.replace("    environment: test\n", "")))).toEqual([
      `${P}: a deploy job needs a GitHub Environment (required reviewers)`,
    ]);
  });

  it("tolerates a workflow without jobs or steps", () => {
    expect(lint("on: push\npermissions: {}\n")).toEqual([]);
    expect(lint(workflow("    steps: nope\n"))).toEqual([]);
    expect(lint("on: push\npermissions: {}\njobs: [x]\n")).toEqual([]);
    expect(lint("on:\npermissions: {}\njobs:\n")).toEqual([]);
    expect(lint("on: push\npermissions: {}\njobs:\n  j:\n")).toHaveLength(1);
    expect(
      lint(workflow(ok + "      - run: |\n          first\n            echo password\n")),
    ).toEqual([`${P} step 3: a script line may print a secret: echo password`]);
    expect(lint("on: push\npermissions:\n  id-token: write\njobs: {}\n")).toEqual([
      "w.yml: permission id-token: write is not allowed here",
    ]);
    expect(lint(workflow("    steps:\n      - nope\n"))).toEqual([]);
  });
});

describe("deployEnvironments", () => {
  it("lists the environments of deploy jobs only", () => {
    const content =
      "jobs:\n  a:\n    steps:\n      - run: build\n  b:\n    environment: one\n    steps:\n      - run: dvt solution deploy z\n  c:\n    steps:\n      - run: dvt solution deploy z\n";
    expect(deployEnvironments(content)).toEqual(["one", ""]);
    expect(deployEnvironments("name: x\n")).toEqual([]);
  });
});

describe("lintCompositeAction", () => {
  it("rejects unpinned actions and unsafe scripts, ignores a missing runs section", () => {
    const action =
      "runs:\n  using: composite\n  steps:\n    - uses: a/b@v1\n    - run: echo ${{ x }}\n";
    expect(lintCompositeAction("a", action)).toEqual([
      'a step 1: "a/b@v1" is not pinned by a 40-hex SHA',
      "a step 2: expressions in run scripts allow injection; pass them through env",
    ]);
    expect(lintCompositeAction("a", "name: x\n")).toEqual([]);
    expect(lintCompositeAction("a", "runs: [x]\n")).toEqual([]);
  });
});
