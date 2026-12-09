// SPDX-License-Identifier: MIT
import type { Class } from "@d365tools/di";
import type { ILogger } from "@d365tools/logging";
import { LogKeys } from "./messages.ts";
import { guard } from "./sequence.ts";
import {
  bindValue,
  createLogger,
  createRuntimeContainer,
  platformGlobalContext,
  registerSelf,
  type RuntimeOptions,
} from "./services.ts";
import { Tokens } from "./tokens.ts";

/** Context of a command: the primary control the command bar passes (form context or grid control). */
export interface CommandContext<TControl> {
  readonly primaryControl: TControl;
}

/**
 * A command bar action (or enable rule). `TControl` is the type of the primary control: a form
 * context on forms, a grid control on grids, `undefined` where the command passes none.
 */
export interface ICommand<TControl = unknown, TArgs extends readonly unknown[] = []> {
  readonly logger: ILogger;
  execute(context: CommandContext<TControl>, ...args: TArgs): unknown;
}

/** What a command entry point declares: the command class and the services it uses. */
export interface CommandConfig<TControl, TArgs extends readonly unknown[]> extends RuntimeOptions {
  readonly command: Class<ICommand<TControl, TArgs>>;
}

/**
 * Creates the function a command bar action calls. Command bar actions need a named function and
 * cannot be registered in code, so they use this entry instead of a form script. Configure the
 * action to pass `PrimaryControl` as the first parameter.
 *
 * Every call gets its own dependency scope with the same built-in tokens as form scripts, except
 * the form and execution context; the primary control is available as `Tokens.PrimaryControl`.
 * The result of `execute` is returned (a promise for asynchronous commands). A failure is logged
 * and yields `undefined`.
 */
export function createCommand<TControl = unknown, TArgs extends readonly unknown[] = []>(
  config: CommandConfig<TControl, TArgs>,
): (primaryControl: TControl, ...args: TArgs) => unknown {
  return (primaryControl, ...args) => {
    const logger = createLogger(config);
    return guard(
      () => {
        const container = createRuntimeContainer(config, logger, platformGlobalContext, [
          bindValue(Tokens.PrimaryControl, primaryControl),
        ]);
        registerSelf(container, config.command);
        return container.resolve(config.command).execute({ primaryControl }, ...args);
      },
      (error) => {
        logger.error(LogKeys.commandFailed, { command: config.command.name, error });
      },
    );
  };
}
