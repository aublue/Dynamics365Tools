// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";
import { BufferingLogger, type ILogger } from "@d365tools/logging";
import { createXrm, installXrm, type XrmInstallation } from "@d365tools/xrm-fake";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  LogKeys,
  Tokens,
  bindClass,
  bindFactory,
  createCommand,
  type CommandContext,
  type ICommand,
} from "../src/index.ts";
import { account_creditLimitTooHigh, accountForm, later } from "./fixtures.ts";

interface IGreeter {
  greet(name: string): string;
}
const Greeter = createToken<IGreeter>("Greeter");

class GermanGreeter implements IGreeter {
  static readonly inject = [Tokens.UserSettings] as const;

  constructor(private readonly settings: Xrm.UserSettings) {}

  greet(name: string): string {
    return `Hallo ${name} (${String(this.settings.languageId)})`;
  }
}

describe("createCommand", () => {
  let installation: XrmInstallation;

  beforeEach(() => {
    installation = installXrm(globalThis, createXrm({ userSettings: { languageId: 1031 } }));
  });

  afterEach(() => {
    installation.uninstall();
  });

  it("resolves the command with built-in tokens and services and returns its result", () => {
    const seen: unknown[] = [];
    class GreetCommand implements ICommand<Xrm.FormContext, [string, number]> {
      static readonly inject = [
        Tokens.Logger,
        Tokens.PrimaryControl,
        Tokens.Translator,
        Tokens.WebApi,
        Greeter,
      ] as const;

      constructor(
        readonly logger: ILogger,
        private readonly control: unknown,
        private readonly translator: ITranslator,
        private readonly webApi: Xrm.WebApi,
        private readonly greeter: IGreeter,
      ) {}

      execute(context: CommandContext<Xrm.FormContext>, name: string, times: number): string {
        seen.push(context.primaryControl, this.control, this.webApi);
        seen.push(this.translator.translate(account_creditLimitTooHigh.key, { max: times }));
        return this.greeter.greet(name);
      }
    }
    const logger = new BufferingLogger();
    const form = accountForm();
    const command = createCommand({
      command: GreetCommand,
      services: [bindClass(Greeter, GermanGreeter)],
      translations: [account_creditLimitTooHigh],
      logger,
    });

    expect(command(form, "Ada", 3)).toBe("Hallo Ada (1031)");
    expect(seen).toEqual([
      form,
      form,
      installation.xrm.WebApi,
      "Das Kreditlimit darf 3 nicht überschreiten.",
    ]);
    expect(logger.entries).toEqual([]);
  });

  it("gives every call its own scope", () => {
    let created = 0;
    class Counter implements ICommand {
      readonly logger = new BufferingLogger();
      readonly id = (created += 1);

      execute(): number {
        return this.id;
      }
    }
    let services = 0;
    const PerCall = createToken<number>("PerCall");
    class Reads implements ICommand {
      static readonly inject = [PerCall] as const;
      readonly logger = new BufferingLogger();

      constructor(private readonly value: number) {}

      execute(): number {
        return this.value;
      }
    }
    const counter = createCommand({ command: Counter });
    const reads = createCommand({
      command: Reads,
      services: [bindFactory(PerCall, () => (services += 1))],
    });

    class Replacement extends Counter {
      override execute(): number {
        return -1;
      }
    }
    const replaced = createCommand({
      command: Counter,
      services: [bindClass(Counter, Replacement)],
    });

    expect([counter(undefined), counter(undefined)]).toEqual([1, 2]);
    expect(replaced(undefined)).toBe(-1);
    expect([reads(undefined), reads(undefined)]).toEqual([1, 2]);
  });

  it("returns a promise for asynchronous commands", async () => {
    class AsyncCommand implements ICommand<undefined, [number]> {
      readonly logger = new BufferingLogger();

      execute(_context: CommandContext<undefined>, value: number): Promise<number> {
        return later(value * 2);
      }
    }
    const command = createCommand({ command: AsyncCommand });

    await expect(command(undefined, 21)).resolves.toBe(42);
  });

  it("logs a failing command with its name and returns undefined", async () => {
    class Broken implements ICommand {
      readonly logger = new BufferingLogger();

      execute(): never {
        throw new Error("boom");
      }
    }
    class Rejects implements ICommand {
      static readonly inject = [Greeter] as const;
      readonly logger = new BufferingLogger();

      constructor(readonly greeter: IGreeter) {}

      execute(): Promise<never> {
        return Promise.reject(new Error("rejected"));
      }
    }
    const logger = new BufferingLogger();

    expect(createCommand({ command: Broken, logger })(undefined)).toBeUndefined();
    await expect(
      createCommand({ command: Rejects, logger, services: [bindClass(Greeter, GermanGreeter)] })(
        undefined,
      ),
    ).resolves.toBeUndefined();
    // Not registered: the command cannot even be created.
    expect(createCommand({ command: Rejects, logger })(undefined)).toBeUndefined();

    expect(
      logger.entries.map((entry) => [entry.level, entry.message, entry.context?.["command"]]),
    ).toEqual([
      ["error", LogKeys.commandFailed, "Broken"],
      ["error", LogKeys.commandFailed, "Rejects"],
      ["error", LogKeys.commandFailed, "Rejects"],
    ]);
    expect(logger.entries[0]?.context?.["error"]).toEqual(new Error("boom"));
  });
});
