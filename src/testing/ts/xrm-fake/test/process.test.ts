// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { XrmFakeError, createFormContext, type FakeFormContext } from "../src/index.ts";

function processForm(activeStage?: string): FakeFormContext {
  return createFormContext({
    entityName: "account",
    process: {
      id: "p1",
      name: "Qualify",
      stages: [
        { id: "s1", name: "Start" },
        { id: "s2", name: "Develop", entityName: "opportunity", category: 2 },
      ],
      ...(activeStage === undefined ? {} : { activeStage }),
    },
  });
}

describe("process data", () => {
  it("reports the active process, stages and the first stage as active", () => {
    const { process } = processForm().data;
    const active = process.getActiveProcess();

    expect(active.getId()).toBe("p1");
    expect(active.getName()).toBe("Qualify");
    expect(active.getStatus()).toBe("active");
    expect(active.isRendered()).toBe(true);
    expect(active.getStages().getLength()).toBe(2);
    expect(process.getActiveStage().getId()).toBe("s1");
    expect(process.getSelectedStage().getId()).toBe("s1");
    expect(active.getStages().get("s1")?.getStatus()).toBe("active");
    expect(active.getStages().get("s2")?.getStatus()).toBe("inactive");
  });

  it("describes stages", () => {
    const stages = processForm("s2").data.process.getActiveProcess().getStages();
    const first = stages.get("s1");
    const second = stages.get("s2");

    expect(first?.getName()).toBe("Start");
    expect(first?.getEntityName()).toBe("account");
    expect(first?.getCategory().getValue()).toBe(0);
    expect(first?.getSteps().getLength()).toBe(0);
    expect(second?.getEntityName()).toBe("opportunity");
    expect(second?.getCategory().getValue()).toBe(2);
    expect(second?.getStatus()).toBe("active");
  });

  it("reports an unknown form without process clearly", () => {
    const { process } = createFormContext({ entityName: "account" }).data;

    expect(() => process.getActiveProcess()).toThrow(XrmFakeError);
    expect(() => process.getActiveProcess()).toThrow(/no active process/);
    expect(() => process.getActiveStage()).toThrow(/stage ''/);
    expect(() => {
      process.setActiveStage("x");
    }).toThrow(/not supported/);
  });

  it("rejects an unknown stage", () => {
    expect(() => {
      processForm().data.process.triggerStageSelected("nope");
    }).toThrow(/stage 'nope'/);
  });
});

describe("process events", () => {
  it("registers, runs and removes handlers of every event", () => {
    const form = processForm();
    const { process } = form.data;
    const seen: string[] = [];
    const handlers = {
      preStage: () => seen.push("preStage"),
      stage: () => seen.push("stage"),
      selected: () => seen.push("selected"),
      preStatus: () => seen.push("preStatus"),
      status: () => seen.push("status"),
    };
    process.addOnPreStageChange(handlers.preStage);
    process.addOnStageChange(handlers.stage);
    process.addOnStageSelected(handlers.selected);
    process.addOnPreProcessStatusChange(handlers.preStatus);
    process.addOnProcessStatusChange(handlers.status);

    process.triggerPreStageChange();
    process.triggerStageChange();
    process.triggerStageSelected("s1");
    process.triggerPreProcessStatusChange();
    process.triggerProcessStatusChange();
    expect(seen).toEqual(["preStage", "stage", "selected", "preStatus", "status"]);

    process.removeOnPreStageChange(handlers.preStage);
    process.removeOnStageChange(handlers.stage);
    process.removeOnStageSelected(handlers.selected);
    process.removeOnPreProcessStatusChange(handlers.preStatus);
    process.removeOnProcessStatusChange(handlers.status);
    process.triggerPreStageChange();
    process.triggerStageChange();
    process.triggerStageSelected("s1");
    process.triggerPreProcessStatusChange();
    process.triggerProcessStatusChange();
    expect(seen).toHaveLength(5);
  });

  it("passes stage, direction and context to stage events", () => {
    const form = processForm();
    const seen: unknown[] = [];
    form.data.process.addOnPreStageChange((context) => {
      const args = context.getEventArgs();
      seen.push(args.getStage().getId(), args.getDirection(), context.getFormContext());
    });

    form.data.process.triggerPreStageChange({ stage: "s2", direction: "Previous" });
    form.data.process.triggerPreStageChange();

    expect(seen).toEqual(["s2", "Previous", form, "s1", "Next", form]);
    expect(form.data.process.getActiveStage().getId()).toBe("s1");
  });

  it("reports preventDefault of the pre events", () => {
    const { process } = processForm().data;
    expect(process.triggerPreStageChange().defaultPrevented).toBe(false);
    expect(process.triggerPreProcessStatusChange().defaultPrevented).toBe(false);

    process.addOnPreStageChange((context) => {
      context.getEventArgs().preventDefault();
    });
    process.addOnPreProcessStatusChange((context) => {
      context.getEventArgs().preventDefault();
    });

    expect(process.triggerPreStageChange().defaultPrevented).toBe(true);
    expect(process.triggerPreProcessStatusChange().defaultPrevented).toBe(true);
  });

  it("moves the active and the selected stage", () => {
    const { process } = processForm().data;
    const stages: string[] = [];
    process.addOnStageChange((context) => stages.push(context.getEventArgs().getStage().getId()));
    process.addOnStageSelected((context) =>
      stages.push(
        (context as Xrm.Events.StageSelectedEventContext).getEventArgs().getStage().getId(),
      ),
    );

    process.triggerStageChange({ stage: "s2" });
    process.triggerStageSelected("s1");

    expect(stages).toEqual(["s2", "s1"]);
    expect(process.getActiveStage().getId()).toBe("s2");
    expect(process.getSelectedStage().getId()).toBe("s1");
  });

  it("passes status and active stage to status events and keeps the status", () => {
    const { process } = processForm().data;
    const seen: unknown[] = [];
    process.addOnPreProcessStatusChange((context) => {
      const args = context.getEventArgs();
      seen.push(args.getStatus(), args.getStage().getId());
    });

    process.triggerPreProcessStatusChange({ status: "aborted" });
    process.triggerPreProcessStatusChange();
    expect(seen).toEqual(["aborted", "s1", "finished", "s1"]);
    expect(process.getActiveProcess().getStatus()).toBe("active");

    process.triggerProcessStatusChange({ status: "aborted" });
    expect(process.getActiveProcess().getStatus()).toBe("aborted");
    process.triggerProcessStatusChange();
    expect(process.getActiveProcess().getStatus()).toBe("finished");
  });

  it("honors the declared status", () => {
    const form = createFormContext({
      entityName: "account",
      process: { id: "p", name: "n", status: "finished", stages: [] },
    });
    expect(form.data.process.getActiveProcess().getStatus()).toBe("finished");
  });
});
