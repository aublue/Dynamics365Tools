// SPDX-License-Identifier: MIT
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  DEFAULT_ASYNC_TIMEOUT_MS,
  FormDataLoadState,
  FormType,
  SaveMode,
  XrmFakeError,
  createFormContext,
} from "../src/index.ts";
import { ACCOUNT_ID, accountForm } from "./fixtures.ts";

const delay = (ms: number): Promise<void> =>
  new Promise((resolve) => {
    setTimeout(resolve, ms);
  });

afterEach(() => {
  vi.useRealTimers();
});

describe("triggerLoad", () => {
  it("runs form editor handlers, ui OnLoad, data OnLoad and Loaded handlers in that order", async () => {
    const form = accountForm();
    const order: string[] = [];
    form.ui.addOnLoad(() => order.push("ui.onLoad"));
    form.data.addOnLoad(() => order.push("data.onLoad"));
    form.ui.addLoaded(() => order.push("ui.loaded"));

    const result = await form.triggerLoad({ handlers: [() => order.push("editor")] });

    expect(order).toEqual(["editor", "ui.onLoad", "data.onLoad", "ui.loaded"]);
    expect(result.timedOutHandlers).toEqual([]);
  });

  it("passes an event context with load state, form and global context", async () => {
    const form = accountForm();
    const seen: unknown[] = [];

    await form.triggerLoad({
      handlers: [
        (context) => {
          seen.push(
            context.getEventArgs().getDataLoadState(),
            context.getFormContext(),
            context.getContext(),
            context.getEventSource(),
          );
        },
      ],
    });

    expect(seen).toEqual([
      FormDataLoadState.InitialLoad,
      form,
      form.globalContext,
      form.data.entity,
    ]);
  });

  it("reports the configured data load state to data OnLoad handlers", async () => {
    const form = accountForm();
    const states: XrmEnum.FormDataLoadState[] = [];
    const handler: Xrm.Events.DataLoadEventHandler = (context) => {
      states.push(context.getEventArgs().getDataLoadState());
    };
    form.data.addOnLoad(handler);

    await form.triggerLoad({ dataLoadState: FormDataLoadState.Refresh });
    form.data.removeOnLoad(handler as Xrm.Events.ContextSensitiveHandler);
    await form.triggerLoad();

    expect(states).toEqual([FormDataLoadState.Refresh]);
  });

  it("shares variables between handlers of one trigger only", async () => {
    const form = accountForm();
    const values: unknown[] = [];
    const writer = (context: Xrm.Events.EventContext): void => {
      values.push(context.getSharedVariable("key"));
      context.setSharedVariable("key", "value");
    };
    const reader = (context: Xrm.Events.EventContext): void => {
      values.push(context.getSharedVariable<string>("key"));
    };

    await form.triggerLoad({ handlers: [writer, reader] });
    await form.triggerLoad({ handlers: [reader] });

    expect(values).toEqual([undefined, "value", undefined]);
  });

  it("awaits async handlers before running the next one", async () => {
    const form = accountForm();
    const order: string[] = [];
    const slow = async (): Promise<void> => {
      await delay(5);
      order.push("slow");
    };

    await form.triggerLoad({ handlers: [slow, () => order.push("next")] });

    expect(order).toEqual(["slow", "next"]);
  });

  it("records handlers exceeding the 10 second limit and continues", async () => {
    vi.useFakeTimers();
    const form = accountForm();
    const after = vi.fn();
    const hanging = (): Promise<void> => new Promise<void>(() => undefined);

    const pending = form.triggerLoad({
      handlers: [hanging, () => new Promise(() => undefined), after],
    });
    await vi.advanceTimersByTimeAsync(DEFAULT_ASYNC_TIMEOUT_MS * 2);

    expect((await pending).timedOutHandlers).toEqual(["hanging", "<anonymous>"]);
    expect(after).toHaveBeenCalledTimes(1);
  });

  it("does not report a handler that settles just within the limit", async () => {
    vi.useFakeTimers();
    const form = accountForm();
    const justInTime = (): Promise<void> => delay(DEFAULT_ASYNC_TIMEOUT_MS - 1);

    const pending = form.triggerLoad({ handlers: [justInTime] });
    await vi.advanceTimersByTimeAsync(DEFAULT_ASYNC_TIMEOUT_MS);

    expect((await pending).timedOutHandlers).toEqual([]);
  });

  it("supports a configurable limit", async () => {
    const form = accountForm({ asyncTimeoutMs: 5 });
    const slow = (): Promise<void> => delay(50);

    expect((await form.triggerLoad({ handlers: [slow] })).timedOutHandlers).toEqual(["slow"]);
  });

  it("ignores late rejections of timed-out handlers", async () => {
    const form = accountForm({ asyncTimeoutMs: 1 });
    const unhandled: unknown[] = [];
    const listener = (reason: unknown): void => {
      unhandled.push(reason);
    };
    process.on("unhandledRejection", listener);
    const late = async (): Promise<void> => {
      await delay(10);
      throw new Error("late");
    };

    try {
      expect((await form.triggerLoad({ handlers: [late] })).timedOutHandlers).toEqual(["late"]);
      await delay(30);
    } finally {
      process.off("unhandledRejection", listener);
    }
    expect(unhandled).toEqual([]);
  });

  it("leaves no timer behind once the handlers settled", async () => {
    vi.useFakeTimers();
    const form = accountForm();

    await form.triggerLoad({ handlers: [() => undefined, () => Promise.resolve()] });

    expect(vi.getTimerCount()).toBe(0);
  });

  it("waits without limit after disableAsyncTimeout()", async () => {
    const form = accountForm({ asyncTimeoutMs: 1 });
    const order: string[] = [];
    const patient = async (context: Xrm.Events.LoadEventContextAsync): Promise<void> => {
      context.getEventArgs().disableAsyncTimeout();
      await delay(20);
      order.push("patient");
    };
    const limited = (): Promise<void> => delay(20);
    const last = (): void => {
      order.push("last");
    };

    const result = await form.triggerLoad({ handlers: [patient, limited, last] });

    expect(result.timedOutHandlers).toEqual(["limited"]);
    expect(order).toEqual(["patient", "last"]);
  });

  it("does not time out handlers with plain return values", async () => {
    const form = accountForm({ asyncTimeoutMs: 1 });
    const results = [null, undefined, {}, { then: 5 }, "text", 0];

    const result = await form.triggerLoad({ handlers: results.map((value) => () => value) });

    expect(result.timedOutHandlers).toEqual([]);
  });

  it("propagates handler errors and rejections", async () => {
    const form = accountForm();

    await expect(
      form.triggerLoad({
        handlers: [
          () => {
            throw new Error("sync");
          },
        ],
      }),
    ).rejects.toThrow("sync");
    await expect(
      form.triggerLoad({ handlers: [() => Promise.reject(new Error("async"))] }),
    ).rejects.toThrow("async");
  });
});

describe("triggerSave", () => {
  it("saves when no handler prevents it", async () => {
    const form = accountForm();
    form.attribute("name").setValue("Fabrikam");
    const saveModes: XrmEnum.SaveMode[] = [];
    form.data.entity.addOnSave((context) => {
      saveModes.push(context.getEventArgs().getSaveMode());
    });

    const result = await form.triggerSave({ saveMode: SaveMode.SaveAndClose });

    expect(result).toEqual({ defaultPrevented: false, saved: true, timedOutHandlers: [] });
    expect(saveModes).toEqual([SaveMode.SaveAndClose]);
    expect(form.data.entity.getIsDirty()).toBe(false);
  });

  it("reports preventDefault() and keeps the form dirty", async () => {
    const form = accountForm();
    form.attribute("name").setValue("Fabrikam");
    const seen: boolean[] = [];
    form.data.entity.addOnSave((context) => {
      const args = context.getEventArgs();
      seen.push(args.isDefaultPrevented());
      args.preventDefault();
      seen.push(args.isDefaultPrevented());
    });

    const result = await form.triggerSave();

    expect(result.defaultPrevented).toBe(true);
    expect(result.saved).toBe(false);
    expect(seen).toEqual([false, true]);
    expect(form.attribute("name").getIsDirty()).toBe(true);
  });

  it("defaults the save mode to Save", async () => {
    const form = accountForm();
    let mode: XrmEnum.SaveMode | undefined;
    form.data.entity.addOnSave((context) => {
      mode = context.getEventArgs().getSaveMode();
    });

    await form.triggerSave();

    expect(mode).toBe(SaveMode.Save);
  });

  it("awaits async OnSave handlers that prevent the save", async () => {
    const form = accountForm();
    form.data.entity.addOnSave(async (context: Xrm.Events.SaveEventContextAsync) => {
      await delay(1);
      context.getEventArgs().preventDefault();
    });

    expect((await form.triggerSave()).defaultPrevented).toBe(true);
  });

  it("lets an OnSave handler disable the async limit", async () => {
    const form = accountForm({ asyncTimeoutMs: 1 });
    form.data.entity.addOnSave(async (context) => {
      context.getEventArgs().disableAsyncTimeout();
      await delay(20);
    });

    expect((await form.triggerSave()).saved).toBe(true);
  });

  it("cancels the save when a handler exceeds the limit", async () => {
    const form = accountForm({ asyncTimeoutMs: 1 });
    const postSave = vi.fn();
    form.data.entity.addOnPostSave(postSave);
    const validateOnServer = (): Promise<void> => delay(20);
    form.data.entity.addOnSave(validateOnServer);

    const result = await form.triggerSave();

    expect(result).toEqual({
      defaultPrevented: false,
      saved: false,
      timedOutHandlers: ["validateOnServer"],
    });
    expect(postSave).not.toHaveBeenCalled();
  });

  it("swallows a failing handler after preventDefaultOnError() and cancels the save", async () => {
    const form = accountForm();
    const failure = new Error("server validation failed");
    form.data.entity.addOnSave((context) => {
      context.getEventArgs().preventDefaultOnError();
      return Promise.reject(failure);
    });

    expect(await form.triggerSave()).toEqual({
      defaultPrevented: true,
      saved: false,
      timedOutHandlers: [],
      handlerError: failure,
    });
  });

  it("propagates handler errors without preventDefaultOnError()", async () => {
    const form = accountForm();
    form.data.entity.addOnSave(() => {
      throw new Error("bug");
    });

    await expect(form.triggerSave()).rejects.toThrow("bug");
  });

  it("gives a new record its id, switches to an update form and runs post-save and data load", async () => {
    const form = createFormContext({
      entityName: "account",
      primaryAttribute: "name",
      attributes: { name: { type: "string", value: "New" } },
    });
    const postSave: unknown[] = [];
    const dataLoad: unknown[] = [];
    form.data.entity.addOnPostSave((context) => {
      const args = context.getEventArgs();
      postSave.push(args.getIsSaveSuccess(), args.getEntityReference(), args.getSaveErrorInfo());
    });
    form.data.addOnLoad((context) => dataLoad.push(context.getEventArgs().getDataLoadState()));

    expect(form.data.entity.getId()).toBe("");
    expect(form.ui.getFormType()).toBe(FormType.Create);
    await form.triggerSave();

    const id = form.data.entity.getId();
    expect(id).toMatch(/^\{[0-9A-F-]{36}\}$/);
    expect(form.ui.getFormType()).toBe(FormType.Update);
    expect(postSave).toEqual([true, { id, entityType: "account", name: "New" }, null]);
    expect(dataLoad).toEqual([FormDataLoadState.Save]);
  });

  it("keeps the id of an existing record", async () => {
    const form = accountForm();
    await form.triggerSave();

    expect(form.data.entity.getId()).toBe(`{${ACCOUNT_ID.toUpperCase()}}`);
  });

  it("reports an injected save failure to post-save handlers", async () => {
    const form = accountForm();
    form.attribute("name").setValue("Fabrikam");
    const outcomes: unknown[] = [];
    form.data.entity.addOnPostSave((context) => {
      const args = context.getEventArgs();
      outcomes.push(args.getIsSaveSuccess(), args.getSaveErrorInfo());
    });
    form.failNextSave({ errorCode: 1, message: "Duplicate" });

    const failed = await form.triggerSave();
    const retried = await form.triggerSave();

    expect([failed.saved, retried.saved]).toEqual([false, true]);
    expect(outcomes).toEqual([false, { errorCode: 1, message: "Duplicate" }, true, null]);
  });

  it("changes nothing and loads no data after an injected failure", async () => {
    const form = createFormContext({
      entityName: "account",
      primaryAttribute: "name",
      attributes: { name: { type: "string", value: "New" } },
    });
    const dataLoad = vi.fn();
    form.data.addOnLoad(dataLoad);
    form.attribute("name").setValue("Changed");
    form.failNextSave();

    await expect(form.data.save()).rejects.toThrow("The save was canceled or failed.");

    expect(dataLoad).not.toHaveBeenCalled();
    expect(form.data.entity.getId()).toBe("");
    expect(form.ui.getFormType()).toBe(FormType.Create);
    expect(form.attribute("name").getIsDirty()).toBe(true);
  });

  it("uses a default error for injected failures", async () => {
    const form = accountForm();
    let info: unknown;
    form.data.entity.addOnPostSave((context) => {
      info = context.getEventArgs().getSaveErrorInfo();
    });
    form.failNextSave();

    await form.triggerSave();

    expect(info).toEqual({ errorCode: -2147220891, message: "Save failed." });
  });

  it("removes save and post-save handlers", async () => {
    const form = accountForm();
    const onSave = vi.fn();
    const postSave = vi.fn();
    form.data.entity.addOnSave(onSave);
    form.data.entity.addOnPostSave(postSave);
    form.data.entity.removeOnSave(onSave);
    form.data.entity.removeOnPostSave(postSave);

    await form.triggerSave();

    expect(onSave).not.toHaveBeenCalled();
    expect(postSave).not.toHaveBeenCalled();
  });
});

describe("data.save, entity.save and refresh", () => {
  it("resolves data.save() after a successful save", async () => {
    const form = accountForm();
    const modes: XrmEnum.SaveMode[] = [];
    form.data.entity.addOnSave((context) => {
      modes.push(context.getEventArgs().getSaveMode());
    });

    await form.data.save();
    await form.data.save({ saveMode: SaveMode.SaveAndNew });

    expect(modes).toEqual([SaveMode.Save, SaveMode.SaveAndNew]);
  });

  it("rejects data.save() when the save is prevented", async () => {
    const form = accountForm();
    form.data.entity.addOnSave((context) => {
      context.getEventArgs().preventDefault();
    });

    await expect(form.data.save()).rejects.toThrow(XrmFakeError);
  });

  it("maps entity save modes", async () => {
    const form = accountForm();
    const modes: XrmEnum.SaveMode[] = [];
    form.data.entity.addOnSave((context) => {
      modes.push(context.getEventArgs().getSaveMode());
    });

    await form.data.entity.save();
    await form.data.entity.save("saveandclose");
    await form.data.entity.save("saveandnew");

    expect(modes).toEqual([SaveMode.Save, SaveMode.SaveAndClose, SaveMode.SaveAndNew]);
  });

  it("refreshes with and without saving", async () => {
    const form = accountForm();
    const onSave = vi.fn();
    const states: XrmEnum.FormDataLoadState[] = [];
    form.data.entity.addOnSave(onSave);
    form.data.addOnLoad((context) => states.push(context.getEventArgs().getDataLoadState()));

    await form.data.refresh(false);
    await form.data.refresh(true);

    expect(onSave).toHaveBeenCalledTimes(1);
    expect(states).toEqual([
      FormDataLoadState.Refresh,
      FormDataLoadState.Save,
      FormDataLoadState.Refresh,
    ]);
  });
});

describe("entity", () => {
  it("reports name, id, reference and primary attribute value", () => {
    const form = accountForm();
    const entity = form.data.entity;

    expect(entity.getEntityName()).toBe("account");
    expect(entity.getId()).toBe(`{${ACCOUNT_ID.toUpperCase()}}`);
    expect(entity.getEntityReference()).toEqual({
      id: entity.getId(),
      entityType: "account",
      name: "Contoso",
    });
    expect(entity.attributes.getLength()).toBe(11);
  });

  it("reports an empty primary value when there is none or it is not text", () => {
    expect(
      createFormContext({ entityName: "account" }).data.entity.getPrimaryAttributeValue(),
    ).toBe("");
    const form = accountForm({ primaryAttribute: "revenue" });
    expect(form.data.entity.getPrimaryAttributeValue()).toBe("");
  });

  it("throws for getDataXml and the business process API", () => {
    const form = accountForm();

    expect(() => form.data.entity.getDataXml()).toThrow(
      "formContext.data.entity.getDataXml is not supported by @d365tools/xrm-fake.",
    );
    expect(() => form.data.process.getActiveStage()).toThrow(
      "formContext.data.process.getActiveStage is not supported",
    );
  });

  it("finds attributes by name, index and predicate", () => {
    const form = accountForm();

    expect(form.getAttribute(0)?.getName()).toBe("name");
    expect(
      form.getAttribute((attribute) => attribute.getAttributeType() === "lookup"),
    ).toHaveLength(1);
    expect(form.getAttribute("missing")).toBeNull();
  });
});
