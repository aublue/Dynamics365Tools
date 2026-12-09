// SPDX-License-Identifier: MIT
/* eslint-disable @typescript-eslint/unbound-method -- handler lists name script methods; the loader calls them with the script as `this` */
import { DiError, createToken } from "@d365tools/di";
import type { ILogger } from "@d365tools/logging";
import { describe, expect, it } from "vitest";
import {
  Tokens,
  bindClass,
  bindFactory,
  bindValue,
  on,
  verifyFormEntry,
  type FieldEventContext,
  type FieldHandlers,
  type FormEventContext,
  type FormTypeBase,
  type IFormScript,
  type IOnChange,
  type IOnLoad,
} from "../src/index.ts";
import { Account, Trace, TracingScript, type AccountMainFormContext } from "./fixtures.ts";

type Form = AccountMainFormContext;

interface IAccountService {
  parentName(): string;
}
const AccountService = createToken<IAccountService>("AccountService");
const Clock = createToken<() => number>("Clock");

class WebApiAccountService implements IAccountService {
  static readonly inject = [Tokens.WebApi, Clock] as const;

  constructor(
    readonly webApi: Xrm.WebApi,
    readonly clock: () => number,
  ) {}

  parentName(): string {
    return "parent";
  }
}

class AddressScript implements IFormScript<Form>, IOnLoad<Form> {
  static readonly inject = [
    Tokens.Logger,
    Tokens.FormContext,
    Tokens.ExecutionContext,
    Tokens.Translator,
    Tokens.UserSettings,
    AccountService,
  ] as const;

  constructor(readonly logger: ILogger) {}

  onLoad(context: FormEventContext<Form>): void {
    this.logger.debug(context.formContext.data.entity.getEntityName());
  }
}

class OwnerScript extends TracingScript {
  static override readonly inject = [Tokens.Logger, Trace, AddressScript];
}

function failure(run: () => void): DiError {
  try {
    run();
  } catch (error: unknown) {
    if (error instanceof DiError) {
      return error;
    }
  }
  throw new Error("Expected a DiError.");
}

describe("verifyFormEntry", () => {
  it("accepts a resolvable configuration without creating anything", () => {
    let created = false;
    const services = [
      bindClass(AccountService, WebApiAccountService),
      bindFactory(Clock, () => {
        created = true;
        return () => 0;
      }),
      Trace,
    ];

    expect(() => {
      verifyFormEntry<Form>({ scripts: [OwnerScript, AddressScript], services });
    }).not.toThrow();
    expect(created).toBe(false);
  });

  it("reports a cycle between scripts", () => {
    class A extends TracingScript {
      static readonly runsAfter: readonly unknown[] = [];
    }
    class B extends TracingScript {
      static readonly runsAfter = [A];
    }
    (A as { runsAfter: readonly unknown[] }).runsAfter = [B];

    const error = failure(() => {
      verifyFormEntry<Form>({ scripts: [A, B], services: [Trace] });
    });

    expect(error.key).toBe("di.cycle");
  });

  it("reports a dependency of a script that is not registered", () => {
    const error = failure(() => {
      verifyFormEntry<Form>({ scripts: [AddressScript] });
    });

    expect(error.key).toBe("di.missingRegistration");
    expect(error.params).toEqual({ token: "AccountService", path: ["AddressScript"] });
    expect(error.message).toBe("No registration for AccountService (required by: AddressScript)");
  });

  it("reports a script class that is injected but not part of the form", () => {
    const error = failure(() => {
      verifyFormEntry<Form>({
        scripts: [OwnerScript],
        services: [bindValue(Trace, new Trace())],
      });
    });

    expect(error.params).toEqual({ token: "AddressScript", path: ["OwnerScript"] });
  });

  it("reports a missing dependency of a service class", () => {
    const viaBinding = failure(() => {
      verifyFormEntry<Form>({
        scripts: [],
        services: [bindClass(AccountService, WebApiAccountService)],
      });
    });
    const viaClass = failure(() => {
      verifyFormEntry<Form>({ scripts: [], services: [WebApiAccountService] });
    });

    expect(viaBinding.params).toEqual({ token: "Clock", path: ["WebApiAccountService"] });
    expect(viaClass.params).toEqual({ token: "Clock", path: ["WebApiAccountService"] });
  });
});

describe("types", () => {
  class TypedScript extends TracingScript implements IOnChange<Form> {
    readonly onChange: FieldHandlers<Form> = [
      on([Account.Fields.Name], this.plain),
      on([Account.Fields.ParentAccountId], this.withParams, true, 2),
      // @ts-expect-error -- the column is not on this form
      on(["telephone1"], this.plain),
      // @ts-expect-error -- wrong parameter type
      on([Account.Fields.Name], this.withParams, "yes", 2),
      // @ts-expect-error -- missing parameter
      on([Account.Fields.Name], this.withParams, true),
      // @ts-expect-error -- too many parameters
      on([Account.Fields.Name], this.plain, 1),
    ];

    plain(context: FieldEventContext<Form>): string {
      return context.name;
    }

    withParams(context: FieldEventContext<Form>, force: boolean, depth: number): string {
      return `${context.name} ${String(force)} ${String(depth)}`;
    }
  }

  it("keeps the fields, handler and params of an entry", () => {
    const script = new TypedScript(undefined as never, new Trace());

    expect(script.onChange[1]).toEqual({
      fields: ["parentaccountid"],
      handler: TypedScript.prototype.withParams,
      params: [true, 2],
    });
    expect(script.onChange[0]?.params).toEqual([]);
  });

  it("binds an entry to its form type", () => {
    interface ContactForm extends FormTypeBase {
      readonly attributes: "firstname";
      readonly controls: "firstname";
      readonly lookups: never;
      readonly tabs: "general";
      readonly subgrids: never;
    }
    class ContactScript implements IFormScript<ContactForm>, IOnChange<ContactForm> {
      readonly logger = undefined as never;
      readonly onChange: FieldHandlers<ContactForm> = [];
    }

    expect(() => {
      // @ts-expect-error -- a script of another form is rejected
      verifyFormEntry<Form>({ scripts: [ContactScript] });
    }).not.toThrow();
  });
});
