// SPDX-License-Identifier: AGPL-3.0-only
import { describe, expect, it } from "vitest";
import {
  applyPackReplacements,
  dropEscapingSchema,
  fileStem,
  fillPlaceholders,
  findEscapingPaths,
  localTarballManifest,
  nugetVersions,
  pinDependencies,
  publishManifest,
  rehomeRootFiles,
  tarballName,
  templateManifest,
  toolManifest,
  versionFromProps,
} from "../src/packaging.ts";

describe("versionFromProps", () => {
  it.each(["0.1.0", "10.20.30", "1.0.0-rc.1", "1.0.0-RC-9"])("reads %s", (version) => {
    expect(versionFromProps(`<P>\n  <VersionPrefix>${version}</VersionPrefix>\n</P>`)).toBe(
      version,
    );
  });

  it.each(["x0.1.0", "0.1.0x", "0.1", "0.1.0-", "a.b.c", " 0.1.0", ""])("rejects %j", (version) => {
    expect(() => versionFromProps(`<VersionPrefix>${version}</VersionPrefix>`)).toThrow(
      `Directory.Build.props: VersionPrefix "${version}" is not a SemVer version`,
    );
  });

  it("rejects a file without a version", () => {
    expect(() => versionFromProps("<Project />")).toThrow('VersionPrefix "" is not');
  });
});

describe("nugetVersions", () => {
  it("reads every PackageVersion", () => {
    const xml = `<ItemGroup>
    <PackageVersion Include="Microsoft.NET.Test.Sdk" Version="18.13.0" />
    <PackageVersion  Include="Jint"
      Version="4.18.2" />
    <PackageReference Include="Other" Version="1.0.0" />
  </ItemGroup>`;

    expect([...nugetVersions(xml)]).toEqual([
      ["Microsoft.NET.Test.Sdk", "18.13.0"],
      ["Jint", "4.18.2"],
    ]);
  });
});

describe("applyPackReplacements", () => {
  const source = [
    "<Project>",
    "  <!-- a normal",
    "  comment -->",
    "  <!-- @pack-replace",
    "  <ItemGroup>",
    '    <PackageReference Include="A" />',
    "  </ItemGroup>",
    "  -->",
    "  <ItemGroup>",
    '    <ProjectReference Include="..\\..\\a.csproj" />',
    "  </ItemGroup>",
    "  <!-- @pack-end -->",
    '  <Import Project="b" />',
    "\t<!-- @pack-replace\r",
    "  <B />",
    "\t-->\r",
    "  <C />",
    "\t<!-- @pack-end -->\r",
    "</Project>",
  ].join("\n");

  it("swaps each block for its commented replacement", () => {
    expect(applyPackReplacements(source, "p.csproj")).toBe(
      [
        "<Project>",
        "  <!-- a normal",
        "  comment -->",
        "  <ItemGroup>",
        '    <PackageReference Include="A" />',
        "  </ItemGroup>",
        '  <Import Project="b" />',
        "  <B />",
        "</Project>",
      ].join("\n"),
    );
  });

  it("keeps text without markers", () => {
    expect(applyPackReplacements("a\n  -->\nb\n", "x")).toBe("a\n  -->\nb\n");
  });

  it.each([
    ["an end without start", "a\n<!-- @pack-end -->\n"],
    ["a start without end", "<!-- @pack-replace\nx\n-->\ny\n"],
    ["an unclosed replacement", "<!-- @pack-replace\nx\n"],
    [
      "a start inside a replacement",
      "<!-- @pack-replace\n<!-- @pack-replace\n-->\n<!-- @pack-end -->\n",
    ],
    ["an end inside a replacement", "<!-- @pack-replace\n<!-- @pack-end -->\n"],
    [
      "a start inside the sources",
      "<!-- @pack-replace\n-->\n<!-- @pack-replace\n<!-- @pack-end -->\n",
    ],
  ])("rejects %s", (_name, text) => {
    expect(() => applyPackReplacements(text, "p.csproj")).toThrow(
      "p.csproj: unbalanced @pack-replace/@pack-end markers",
    );
  });
});

describe("rehomeRootFiles", () => {
  const names = ["tsconfig.base.json", "schemas/a_b.json", "global-x.json"];

  it("points a root-level file at the template root", () => {
    expect(rehomeRootFiles('"../../tsconfig.base.json"', "", 2, names)).toBe(
      '"./tsconfig.base.json"',
    );
  });

  it("points nested files at the template root", () => {
    expect(
      rehomeRootFiles(
        '{ "extends": "../../../tsconfig.base.json", "s": "../../../schemas/a_b.json", "g": "../../../global-x.json" }',
        "frontend",
        2,
        names,
      ),
    ).toBe(
      '{ "extends": "../tsconfig.base.json", "s": "../schemas/a_b.json", "g": "../global-x.json" }',
    );
    expect(rehomeRootFiles("../../../../../tsconfig.base.json", "a/b", 3, names)).toBe(
      "../../tsconfig.base.json",
    );
  });

  it("leaves other references alone", () => {
    const text = '"../tsconfig.base.json" "../../../other.json" "../../../../tsconfig.base.json"';
    expect(rehomeRootFiles(text, "frontend", 2, names)).toBe(text);
  });
});

describe("findEscapingPaths", () => {
  it("lists relative paths that leave the root", () => {
    expect(
      findEscapingPaths(
        'a "../../src/x.cs" and ..\\..\\..\\b\\c.csproj, ../ok.ts\n../../../two',
        "backend/Plugins",
      ),
    ).toEqual(["..\\..\\..\\b\\c.csproj,", "../../../two"]);
  });

  it("accepts paths that stay inside", () => {
    expect(findEscapingPaths("../../x and ../y", "a/b")).toEqual([]);
    expect(findEscapingPaths("./x and a/b", "")).toEqual([]);
  });

  it("treats the root folder as level zero", () => {
    expect(findEscapingPaths("see ../x", "")).toEqual(["../x"]);
  });
});

describe("dropEscapingSchema", () => {
  it("removes schema lines that leave the root and keeps the rest", () => {
    const text = [
      "{",
      '  "$schema": "../../../schemas/a.json",',
      '  "name": "../../../x",',
      '  "$schema-like": "../../../y"',
      "}",
    ].join("\n");

    expect(dropEscapingSchema(text, "configdata")).toBe(
      ["{", '  "name": "../../../x",', '  "$schema-like": "../../../y"', "}"].join("\n"),
    );
  });

  it("keeps schema lines inside the root", () => {
    const text = '{\n"$schema": "../schemas/a.json"\n}';
    expect(dropEscapingSchema(text, "configdata")).toBe(text);
  });
});

describe("fillPlaceholders", () => {
  const nuget = new Map([["Jint", "4.18.2"]]);

  it("fills the version and NuGet versions", () => {
    expect(
      fillPlaceholders(
        "v={{version}} j={{nuget:Jint}} k={{nuget:Jint}} {{version}}",
        "1.2.3",
        nuget,
        "f",
      ),
    ).toBe("v=1.2.3 j=4.18.2 k=4.18.2 1.2.3");
  });

  it("leaves an empty id as text", () => {
    expect(fillPlaceholders("{{nuget:}}", "1.2.3", nuget, "f")).toBe("{{nuget:}}");
  });

  it("rejects unknown packages", () => {
    expect(() =>
      fillPlaceholders("{{nuget:Nope.Pkg}}", "1", nuget, "Directory.Packages.props"),
    ).toThrow(
      "Directory.Packages.props: no version for NuGet package Nope.Pkg in Directory.Packages.props",
    );
  });
});

describe("pinDependencies", () => {
  it("pins own and pinned packages and keeps explicit ranges", () => {
    expect(
      pinDependencies(
        { "@d365tools/di": "*", vitest: "*", webpack: "5.1.0", "@d365tools/x": "^1.0.0" },
        "0.1.0",
        { vitest: "5.1.2", webpack: "9.9.9" },
      ),
    ).toEqual({
      "@d365tools/di": "0.1.0",
      vitest: "5.1.2",
      webpack: "5.1.0",
      "@d365tools/x": "^1.0.0",
    });
  });

  it("rejects an unpinned foreign package", () => {
    expect(() => pinDependencies({ "d365tools/x": "*" }, "0.1.0", {})).toThrow(
      'd365tools/x: "*" range without a pinned version in the root package.json',
    );
  });
});

describe("templateManifest", () => {
  it("pins every dependency field and keeps the rest", () => {
    const manifest = {
      name: "@d365tools/template-frontend",
      private: true,
      scripts: { test: "vitest" },
      dependencies: { "@d365tools/di": "*" },
      devDependencies: { vitest: "*" },
      peerDependencies: { "@types/xrm": "9.0.97" },
      optionalDependencies: { "@d365tools/logging": "*" },
    };

    expect(templateManifest(manifest, "0.2.0", { vitest: "5.1.2" })).toEqual({
      ...manifest,
      dependencies: { "@d365tools/di": "0.2.0" },
      devDependencies: { vitest: "5.1.2" },
      optionalDependencies: { "@d365tools/logging": "0.2.0" },
    });
  });

  it("adds no missing fields", () => {
    expect(templateManifest({ name: "x" }, "0.2.0", {})).toEqual({ name: "x" });
  });
});

describe("publishManifest", () => {
  const manifest = {
    name: "@d365tools/validation",
    version: "0.0.0",
    license: "MIT",
    type: "module",
    exports: { ".": "./src/index.ts", "./form": "./src/form/index.ts" },
    scripts: { test: "vitest" },
    dependencies: { "@d365tools/errors": "*", "terser-webpack-plugin": "5.6.1" },
    peerDependencies: { "@types/xrm": "9.0.97" },
    devDependencies: { "@d365tools/xrm-fake": "*" },
  };

  it("publishes dist exports with types and pinned own dependencies", () => {
    expect(publishManifest(manifest, "0.1.0", "MIT")).toEqual({
      name: "@d365tools/validation",
      version: "0.1.0",
      license: "MIT",
      type: "module",
      exports: {
        ".": { types: "./dist/index.d.ts", default: "./dist/index.js" },
        "./form": { types: "./dist/form/index.d.ts", default: "./dist/form/index.js" },
      },
      types: "./dist/index.d.ts",
      files: ["dist"],
      dependencies: { "@d365tools/errors": "0.1.0", "terser-webpack-plugin": "5.6.1" },
      peerDependencies: { "@types/xrm": "9.0.97" },
      publishConfig: { access: "public", provenance: true },
    });
  });

  it("has no top-level types without a main export", () => {
    const published = publishManifest(
      { name: "a", license: "MIT", exports: { "./x": "./src/x.ts" } },
      "0.1.0",
      "MIT",
    );
    expect(published["types"]).toBeUndefined();
    expect(published["exports"]).toEqual({
      "./x": { types: "./dist/x.d.ts", default: "./dist/x.js" },
    });
  });

  it("rejects a wrong license", () => {
    expect(() =>
      publishManifest({ ...manifest, license: "AGPL-3.0-only" }, "0.1.0", "MIT"),
    ).toThrow("@d365tools/validation: license must be MIT");
  });

  it.each(["./src/a.tsx", "lib/./src/a.ts", "./src/.ts", "./lib/a.ts", "./src/a.ts.map"])(
    "rejects the export target %s",
    (target) => {
      expect(() =>
        publishManifest({ ...manifest, exports: { ".": target } }, "0.1.0", "MIT"),
      ).toThrow(`export target "${target}" is not a ./src/**/*.ts file`);
    },
  );

  it("rejects a non-string export target", () => {
    expect(() =>
      publishManifest({ ...manifest, exports: { ".": { import: "./src/a.ts" } } }, "0.1.0", "MIT"),
    ).toThrow('export target {"import":"./src/a.ts"} is not');
  });
});

describe("localTarballManifest", () => {
  it("points own packages at tarballs in every dependency field", () => {
    const tarballs = { "@d365tools/di": "file:/p/di.tgz", "@d365tools/x": "file:/p/x.tgz" };

    expect(
      localTarballManifest(
        {
          name: "app",
          dependencies: { "@d365tools/di": "0.1.0", webpack: "5.1.0" },
          devDependencies: { "@d365tools/x": "0.1.0" },
        },
        tarballs,
      ),
    ).toEqual({
      name: "app",
      dependencies: { "@d365tools/di": "file:/p/di.tgz", webpack: "5.1.0" },
      devDependencies: { "@d365tools/x": "file:/p/x.tgz" },
    });
  });
});

describe("names", () => {
  it("derives file names from package names", () => {
    expect(fileStem("@d365tools/di")).toBe("d365tools-di");
    expect(fileStem("x@y")).toBe("x@y");
    expect(tarballName("@d365tools/webresource-build", "0.1.0")).toBe(
      "d365tools-webresource-build-0.1.0.tgz",
    );
  });
});

describe("toolManifest", () => {
  it("pins the own tools and keeps the others", () => {
    const manifest = {
      version: 1,
      tools: {
        "d365tools.cli": { version: "0.0.1", commands: ["dvt"] },
        "d365tools.mcp.host": { version: "0.0.1", commands: ["d365tools-mcp"] },
        "microsoft.powerapps.cli.tool": { version: "2.16.1", commands: ["pac"] },
      },
    };

    expect(toolManifest(manifest, "0.3.0")).toEqual({
      version: 1,
      tools: {
        "d365tools.cli": { version: "0.3.0", commands: ["dvt"] },
        "d365tools.mcp.host": { version: "0.3.0", commands: ["d365tools-mcp"] },
        "microsoft.powerapps.cli.tool": { version: "2.16.1", commands: ["pac"] },
      },
    });
  });

  it("matches the own prefix at the start of the name only", () => {
    const tools = { "d365tools.cli": { version: "0.0.1" }, "x.d365tools.y": { version: "1.0.0" } };

    expect(toolManifest({ tools }, "0.3.0")).toEqual({
      tools: { "d365tools.cli": { version: "0.3.0" }, "x.d365tools.y": { version: "1.0.0" } },
    });
  });

  it("rejects a manifest without dvt", () => {
    expect(() => toolManifest({ tools: {} }, "0.3.0")).toThrow(
      ".config/dotnet-tools.json: tool d365tools.cli is missing",
    );
  });
});
