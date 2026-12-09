// SPDX-License-Identifier: MIT
import {
  createContainer,
  type Class,
  type Container,
  type Injectable,
  type Key,
  type Lifetime,
  type Resolver,
} from "@d365tools/di";
import {
  Translator,
  createCatalog,
  languageFromLcid,
  type ITranslator,
  type TranslationEntry,
} from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";
import { ConsoleLogger, readLogLevel } from "./console-logger.ts";
import { runtimeMessages } from "./messages.ts";
import { Tokens } from "./tokens.ts";

/** A registration under a token. Create it with {@link bindClass}, {@link bindValue} or {@link bindFactory}. */
export interface ServiceBinding {
  /** The class behind the binding, if any; used to check its dependencies. */
  readonly uses?: Class<unknown>;
  register(container: Container): void;
}

/** A service: a class registered as its own key, or a binding under a token. */
export type ServiceRegistration = Class<unknown> | ServiceBinding;

/** Registers a class under a key. Its `static inject` list is type-checked against the constructor. */
export function bindClass<T, C extends Class<T>>(
  key: Key<T>,
  cls: C & Injectable<C>,
  lifetime?: Lifetime,
): ServiceBinding {
  return { uses: cls, register: (container) => container.useClass(key, cls as never, lifetime) };
}

/** Registers a fixed value under a key. */
export function bindValue<T>(key: Key<T>, value: T): ServiceBinding {
  return { register: (container) => container.useValue(key, value) };
}

/** Registers a factory under a key. */
export function bindFactory<T>(
  key: Key<T>,
  factory: (resolver: Resolver) => T,
  lifetime?: Lifetime,
): ServiceBinding {
  return { register: (container) => container.useFactory(key, factory, lifetime) };
}

/** Settings shared by form entries and commands. */
export interface RuntimeOptions {
  /** Services the scripts or the command depend on. They may replace built-in tokens. */
  readonly services?: readonly ServiceRegistration[];
  /** Translation entries of the application, in addition to the runtime's own. */
  readonly translations?: Iterable<TranslationEntry>;
  /** Logger to use instead of the console logger. */
  readonly logger?: ILogger;
}

/** The classes among the services, including the ones behind class bindings. */
export function serviceClasses(services: readonly ServiceRegistration[]): Class<unknown>[] {
  return services
    .map((service) => (typeof service === "function" ? service : service.uses))
    .filter((cls) => cls !== undefined);
}

/** Registers a class as its own key unless that key is already registered. */
export function registerSelf(container: Container, cls: Class<unknown>): void {
  if (!container.has(cls)) {
    container.useClass(cls, cls as never);
  }
}

function register(container: Container, services: readonly ServiceRegistration[]): void {
  for (const service of services) {
    if (typeof service === "function") {
      registerSelf(container, service);
    } else {
      service.register(container);
    }
  }
}

/** The global context for code that has no execution context, read from the platform when needed. */
export function platformGlobalContext(): Xrm.GlobalContext {
  return Xrm.Utility.getGlobalContext();
}

/** The logger of an entry: the configured one, otherwise a console logger at the flagged level. */
export function createLogger(options: RuntimeOptions): ILogger {
  return options.logger ?? new ConsoleLogger(readLogLevel());
}

/** Translator over the runtime's and the application's entries in the language of the user. */
export function createTranslator(
  options: RuntimeOptions,
  userSettings: () => Xrm.UserSettings,
): ITranslator {
  const catalog = createCatalog([...runtimeMessages, ...(options.translations ?? [])]);
  return new Translator(catalog, {
    getLanguage: () => languageFromLcid(userSettings().languageId),
  });
}

/**
 * Creates the container of one form instance or one command call: built-in tokens first, then
 * `builtIns`, then the configured services (so services can replace built-ins).
 */
export function createRuntimeContainer(
  options: RuntimeOptions,
  logger: ILogger,
  globalContext: () => Xrm.GlobalContext,
  builtIns: readonly ServiceBinding[],
): Container {
  const container = createContainer()
    .useValue(Tokens.Logger, logger)
    .useFactory(Tokens.UserSettings, () => globalContext().userSettings)
    .useFactory(Tokens.Translator, (resolver) =>
      createTranslator(options, () => resolver.resolve(Tokens.UserSettings)),
    )
    .useFactory(Tokens.WebApi, () => Xrm.WebApi);
  register(container, [...builtIns, ...(options.services ?? [])]);
  return container;
}
