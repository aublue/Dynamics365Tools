// SPDX-License-Identifier: AGPL-3.0-only
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { lintContainerfile } from "../src/containerfile.ts";

const D = `@sha256:${"a".repeat(64)}`;
const good = `# comment\nFROM --platform=x sdk:1${D} AS build\n\nFROM rt:1${D}\nUSER 1654:1654\nENTRYPOINT ["dotnet", "x.dll"]\n`;
const lint = (content: string): string[] => lintContainerfile("f", content);

describe("lintContainerfile", () => {
  it("accepts a compliant file", () => {
    expect(lint(good)).toEqual([]);
  });

  it("ignores comments, blank lines and indentation, and splits on any whitespace", () => {
    const messy =
      "  # c\r\n \t \n\t  # d\r\n" + good.replace(/ /g, "\t\t").replace(/\n/g, " \r\n  ");
    expect(lint(messy)).toEqual([]);
    expect(lint("#FROM x\n" + good)).toEqual([]);
    expect(lint(good + "  \t  \n#\n")).toEqual([]);
    expect(lint(good.replace("USER 1654:1654", "USER   root   "))).toHaveLength(1);
  });

  it("requires a multi-stage build", () => {
    expect(lint(good.replace(/FROM rt.*\n/, ""))).toEqual([
      "f: expected a multi-stage build (at least two FROM lines)",
    ]);
  });

  it("requires digest-pinned images", () => {
    expect(lint(good.replace("FROM rt:1", "from rt:1 ").replace(D + "\nUSER", "\nUSER"))).toEqual([
      "f: base image is not pinned by digest: rt:1",
    ]);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1${D}x`))).toEqual([
      `f: base image is not pinned by digest: sdk:1${D}x`,
    ]);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1${D.replace("a", "g")}`))).toHaveLength(1);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1${D.replace("a", "A")}`))).toHaveLength(1);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1${D.slice(0, -1)}`))).toHaveLength(1);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1${D.replace("a", "aa")}`))).toHaveLength(1);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1@sha256:${"0123456789abcdef".repeat(4)}`))).toEqual(
      [],
    );
    expect(lint(good.replace(`sdk:1${D}`, "sdk:1"))).toEqual([
      "f: base image is not pinned by digest: sdk:1",
    ]);
    expect(lint(good.replace(`sdk:1${D}`, `sdk:1@sha256:zz${"a".repeat(64)}`))).toHaveLength(1);
    expect(lint("FROM --platform=x\n" + good)).toHaveLength(1);
  });

  it("requires a non-root final USER", () => {
    const noUser = good.replace("USER 1654:1654\n", "");
    const expected = ["f: the final stage must set a non-root USER"];
    expect(lint(noUser)).toEqual(expected);
    expect(lint(noUser + "USER root\n")).toEqual(expected);
    expect(lint(noUser + "USER 0\n")).toEqual(expected);
    expect(lint(noUser + "USER 0:0\n")).toEqual(expected);
    expect(lint(noUser + "USER root:root\n")).toEqual(expected);
    expect(lint(noUser.replace("ENTRYPOINT", "USER 1654\nENTRYPOINT"))).toEqual([]);
    expect(lint(noUser.replace("ENTRYPOINT", "USER 10\nENTRYPOINT"))).toEqual([]);
    expect(lint("USER root\n" + good)).toEqual([]);
    expect(lint(good + "USER root\n")).toEqual(expected);
  });

  it("rejects ADD of a URL but allows a local ADD", () => {
    expect(lint(good + "ADD https://example.invalid/x /x\n")).toEqual([
      "f: ADD of a URL is not allowed",
    ]);
    expect(lint(good + "add http://example.invalid/x /x\n")).toHaveLength(1);
    expect(lint(good + "ADD local.tar /x\n")).toEqual([]);
    expect(lint(good + "ADD\n")).toEqual([]);
    expect(lint(good + "ADD a b:/c\n")).toEqual([]);
    expect(lint(good + "COPY https://example.invalid/x /x\n")).toEqual([]);
  });

  it("rejects secret-like ENV and ARG values", () => {
    const message = ["f: secret-like value set in ENV or ARG"];
    expect(lint(good + "ENV API_TOKEN=abc\n")).toEqual(message);
    expect(lint(good + "ARG db_password=abc\n")).toEqual(message);
    expect(lint(good + "ENV MY_SECRET_X=abc\n")).toEqual(message);
    expect(lint(good + "ENV SIGNING_KEY=abc\n")).toEqual(message);
    expect(lint(good + "ENV APP_PASSWORD=abc\n")).toEqual(message);
    expect(lint(good + "ARG TOKEN_NAME=\n")).toEqual([]);
    expect(lint(good + "ARG TOKEN\n")).toEqual([]);
    expect(lint(good + "ENV MODE=abc\n")).toEqual([]);
    expect(lint(good + "ENV\n")).toEqual([]);
    expect(lint(good + "ENV TOKEN==\n")).toEqual([]);
    expect(lint(good + "ENV TOKEN=a=b\n")).toEqual(message);
    expect(lint(good + "ENV TOKEN\n")).toEqual([]);
    expect(lint(good + "LABEL TOKEN=abc\n")).toEqual([]);
    expect(lint(good + "ENV A=1 API_TOKEN=abc\n")).toEqual([]);
    expect(lint(good + "RUN echo ENV A_TOKEN=x\n")).toEqual([]);
  });

  it("requires the exec form of ENTRYPOINT", () => {
    const message = ["f: ENTRYPOINT must use the exec form"];
    expect(lint(good.replace(/ENTRYPOINT.*\n/, "ENTRYPOINT dotnet x.dll\n"))).toEqual(message);
    expect(lint(good.replace(/ENTRYPOINT.*\n/, ""))).toEqual(message);
    expect(lint(good.replace(/ENTRYPOINT.*\n/, "ENTRYPOINT\n"))).toEqual(message);
    expect(lint(good.replace(/ENTRYPOINT.*\n/, 'CMD ["x"]\n'))).toEqual(message);
    expect(lint(good.replace(/ENTRYPOINT.*\n/, "ENTRYPOINT x [\n"))).toEqual(message);
    expect(lint(good.replace("ENTRYPOINT", "entrypoint"))).toEqual([]);
  });

  it("passes for the repository Containerfile", async () => {
    const path = join(import.meta.dirname, "../../../container/Containerfile");
    expect(lintContainerfile("container/Containerfile", await readFile(path, "utf8"))).toEqual([]);
  });
});
