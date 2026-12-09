// SPDX-License-Identifier: MIT
import type { FakeProcessFlow } from "@d365tools/xrm-fake";
import { describe, expect, it } from "vitest";
import {
  LogKeys,
  on,
  type FieldEventContext,
  type FieldHandlers,
  type FormEventContext,
  type FormScriptHandlers,
  type StageChangeEventContext,
  type IOnChange,
  type IOnLookupTagClick,
  type IOnOutputChange,
  type IOnPreSearch,
  type IOnSubgridLoad,
  type IOnTabStateChange,
  type LookupTagClickEventContext,
  type LookupTagClickHandlers,
  type OutputChangeEventContext,
  type OutputChangeHandlers,
  type PreSearchEventContext,
  type PreSearchHandlers,
  type SubgridEventContext,
  type SubgridHandlers,
  type TabEventContext,
  type TabHandlers,
} from "../src/index.ts";
import {
  Account,
  TracingScript,
  harness,
  CORRELATION_ID,
  later,
  settle,
  type AccountMainFormContext,
} from "./fixtures.ts";

type Form = AccountMainFormContext;

const FILTER = "<filter><condition attribute='statecode' operator='eq' value='0'/></filter>";

describe("field handler lists", () => {
  class DescriptionScript extends TracingScript implements IOnChange<Form> {
    readonly onChange: FieldHandlers<Form> = [
      on([Account.Fields.Name, Account.Fields.CreditLimit], this.describe),
      on([Account.Fields.ParentAccountId], this.loadParent, true, "parent"),
      on([Account.Fields.Name], this.second),
      { fields: [Account.Fields.CreditLimit], handler: this.second },
    ];

    describe(context: FieldEventContext<Form>): void {
      this.trace.add(`describe ${context.name} ${JSON.stringify(context.element.getValue())}`);
    }

    loadParent(context: FieldEventContext<Form>, force: boolean, label: string): void {
      this.trace.add(`loadParent ${context.name} ${String(force)} ${label}`);
    }

    second(context: FieldEventContext<Form>, ...rest: unknown[]): void {
      this.trace.add(`rest ${String(rest.length)}`);
      const viaEvent = context.executionContext.getEventSource();
      this.trace.add(`second ${String(viaEvent === context.element)}`);
      this.trace.add(String(context.formContext === context.executionContext.getFormContext()));
    }
  }

  it("calls the handlers of a field in list order with the script as this and the params", async () => {
    const { form, load, trace } = harness([DescriptionScript]);
    await load();

    form.attribute("name").simulateUserInput("Fabrikam");
    expect(trace.events).toEqual(['describe name "Fabrikam"', "rest 0", "second true", "true"]);

    trace.events.length = 0;
    form.attribute("parentaccountid").fireOnChange();
    form.attribute("creditlimit").simulateUserInput(5);
    expect(trace.events).toEqual([
      "loadParent parentaccountid true parent",
      "describe creditlimit 5",
      "rest 0",
      "second true",
      "true",
    ]);
  });

  it("registers one platform handler per field, also for several scripts", async () => {
    class OtherScript extends TracingScript implements IOnChange<Form> {
      readonly onChange: FieldHandlers<Form> = [on([Account.Fields.Name], this.changed)];

      changed(): void {
        this.trace.add("other");
      }
    }
    const { form, load, trace } = harness([DescriptionScript, OtherScript]);
    await load();
    trace.events.length = 0;

    form.attribute("name").fireOnChange();

    expect(trace.events).toEqual([
      'describe name "Contoso"',
      "rest 0",
      "second true",
      "true",
      "other",
    ]);
  });

  it("warns about a field that is not on the form and wires the rest", async () => {
    class Lenient extends TracingScript implements IOnChange<Form> {
      readonly onChange: FieldHandlers<Form> = [
        on([Account.Fields.CreditLimit, Account.Fields.Name], this.changed),
      ];

      changed(context: FieldEventContext<Form>): void {
        this.trace.add(context.name);
      }
    }
    const { form, load, logger, trace } = harness(
      [Lenient],
      {},
      {
        attributes: { name: { type: "string", value: "Contoso" } },
        controls: {},
        tabs: {},
      },
    );

    await load();
    form.attribute("name").fireOnChange();

    expect(trace.events).toEqual(["name"]);
    expect(logger.entries).toEqual([
      {
        level: "warn",
        message: LogKeys.elementMissing,
        context: { correlationId: CORRELATION_ID, event: "onChange", name: "creditlimit" },
      },
    ]);
  });
});

describe("control, tab and subgrid handler lists", () => {
  class PartsScript
    extends TracingScript
    implements
      IOnPreSearch<Form>,
      IOnLookupTagClick<Form>,
      IOnOutputChange<Form>,
      IOnTabStateChange<Form>,
      IOnSubgridLoad<Form>
  {
    readonly onPreSearch: PreSearchHandlers<Form> = [
      on([Account.Fields.ParentAccountId], this.filterParents, FILTER),
    ];
    readonly onLookupTagClick: LookupTagClickHandlers<Form> = [
      on([Account.Fields.ParentAccountId], this.tagClicked),
    ];
    readonly onOutputChange: OutputChangeHandlers<Form> = [
      on([Account.Controls.HeaderName], this.outputChanged),
    ];
    readonly onTabStateChange: TabHandlers<Form> = [
      on([Account.Tabs.Details, Account.Tabs.General], this.tabChanged),
    ];
    readonly onSubgridLoad: SubgridHandlers<Form> = [
      on([Account.Controls.Contacts], this.gridLoaded),
    ];

    filterParents(context: PreSearchEventContext<Form>, filter: string): void {
      context.element.addCustomFilter(filter);
    }

    tagClicked(context: LookupTagClickEventContext<Form>): void {
      const args = context.executionContext.getEventArgs();
      this.trace.add(`tag ${context.name} ${String(args.getTagValue().name)}`);
      args.preventDefault();
    }

    outputChanged(context: OutputChangeEventContext<Form>): void {
      this.trace.add(`output ${context.name} ${context.element.getName()}`);
    }

    tabChanged(context: TabEventContext<Form>): void {
      this.trace.add(`tab ${context.name} ${context.element.getDisplayState()}`);
    }

    gridLoaded(context: SubgridEventContext<Form>): void {
      this.trace.add(`grid ${context.name} ${context.element.getEntityName()}`);
    }
  }

  it("applies PreSearch filters synchronously", async () => {
    const { form, load } = harness([PartsScript]);
    await load();

    expect(form.control("parentaccountid").triggerPreSearch()).toEqual([{ filter: FILTER }]);
  });

  it("wires lookup tag clicks, output changes, tab state changes and subgrid loads", async () => {
    const { form, load, logger, trace } = harness([PartsScript]);
    await load();

    const prevented = form
      .control("parentaccountid")
      .triggerLookupTagClick({ id: "{1}", entityType: "account", name: "Parent" });
    form.control("header_name").triggerOutputChange();
    form.tab("details").triggerTabStateChange();
    form.tab("general").triggerTabStateChange();
    form.gridControl("contacts").triggerLoad();

    expect(prevented).toBe(true);
    expect(trace.events).toEqual([
      "tag parentaccountid Parent",
      "output header_name header_name",
      "tab details expanded",
      "tab general expanded",
      "grid contacts contact",
    ]);
    expect(logger.entries).toEqual([]);
  });

  it("warns about a control or tab that is not on the form", async () => {
    const { load, logger } = harness([PartsScript], {}, { controls: {}, tabs: {} });

    await load();

    expect(logger.entries.map((entry) => [entry.level, entry.message, entry.context])).toEqual([
      [
        "warn",
        LogKeys.elementMissing,
        { correlationId: CORRELATION_ID, event: "onOutputChange", name: "header_name" },
      ],
      [
        "warn",
        LogKeys.elementMissing,
        { correlationId: CORRELATION_ID, event: "onSubgridLoad", name: "contacts" },
      ],
      [
        "warn",
        LogKeys.elementMissing,
        { correlationId: CORRELATION_ID, event: "onTabStateChange", name: "details" },
      ],
      [
        "warn",
        LogKeys.elementMissing,
        { correlationId: CORRELATION_ID, event: "onTabStateChange", name: "general" },
      ],
    ]);
  });

  it("awaits an asynchronous handler before the next one of the same event", async () => {
    class SlowTab extends TracingScript implements IOnTabStateChange<Form> {
      readonly onTabStateChange: TabHandlers<Form> = [
        on([Account.Tabs.General], this.slow),
        on([Account.Tabs.General], this.fast),
      ];

      async slow(): Promise<void> {
        await later(undefined);
        this.trace.add("slow");
      }

      fast(): void {
        this.trace.add("fast");
      }
    }
    const { form, load, trace } = harness([SlowTab]);
    await load();

    form.tab("general").triggerTabStateChange();
    expect(trace.events).toEqual([]);
    await later(undefined);
    await settle();

    expect(trace.events).toEqual(["slow", "fast"]);
  });
});

describe("business process events", () => {
  const PROCESS = {
    id: "qualify",
    name: "Qualify",
    stages: [
      { id: "lead", name: "Lead" },
      { id: "propose", name: "Propose" },
    ],
  };
  const PROCESS_EVENTS = {
    onPreStageChange: (process: FakeProcessFlow) => process.triggerPreStageChange(),
    onStageChange: (process: FakeProcessFlow) => {
      process.triggerStageChange();
    },
    onStageSelected: (process: FakeProcessFlow) => {
      process.triggerStageSelected("propose");
    },
    onPreProcessStatusChange: (process: FakeProcessFlow) => process.triggerPreProcessStatusChange(),
    onProcessStatusChange: (process: FakeProcessFlow) => {
      process.triggerProcessStatusChange();
    },
  } as const;
  type ProcessEvent = keyof typeof PROCESS_EVENTS;
  const REGISTRATIONS = {
    onPreStageChange: "preStageChangeHandlers",
    onStageChange: "stageChangeHandlers",
    onStageSelected: "stageSelectedHandlers",
    onPreProcessStatusChange: "preStatusChangeHandlers",
    onProcessStatusChange: "statusChangeHandlers",
  } as const;

  function processScript(
    event: ProcessEvent,
    seen: FormEventContext<Form>[],
  ): new (...args: never[]) => TracingScript {
    class ProcessScript extends TracingScript {}
    const handlers: FormScriptHandlers<Form> = {
      [event](this: ProcessScript, context: FormEventContext<Form>) {
        this.trace.add(event);
        seen.push(context);
      },
    };
    Object.assign(ProcessScript.prototype, handlers);
    return ProcessScript;
  }

  it.each(Object.keys(PROCESS_EVENTS) as ProcessEvent[])(
    "registers %s for its own platform event only",
    async (event) => {
      const seen: FormEventContext<Form>[] = [];
      const { form, load, trace } = harness([processScript(event, seen)], {}, { process: PROCESS });

      await load();
      const { process } = form.data;
      const registered = Object.entries(REGISTRATIONS).filter(
        ([, list]) => process[list].snapshot().length > 0,
      );
      expect(registered.map(([name]) => name)).toEqual([event]);
      PROCESS_EVENTS[event](process);

      expect(trace.events).toEqual([event]);
      expect(seen).toHaveLength(1);
      expect(seen[0]?.formContext).toBe(form);
      expect(seen[0]?.executionContext.getFormContext()).toBe(form);
    },
  );

  it("lets a pre-event handler prevent the stage change", async () => {
    class Guard extends TracingScript {
      onPreStageChange(context: StageChangeEventContext<Form>): void {
        context.executionContext.getEventArgs().preventDefault();
      }
    }
    const { form, load } = harness([Guard], {}, { process: PROCESS });

    await load();

    expect(form.data.process.triggerPreStageChange().defaultPrevented).toBe(true);
  });

  it("does not touch the business process when no script handles its events", async () => {
    const { form, load, logger } = harness([TracingScript as never]);

    await load();

    for (const list of Object.values(REGISTRATIONS)) {
      expect(form.data.process[list].snapshot()).toEqual([]);
    }
    expect(logger.entries).toEqual([]);
  });
});
