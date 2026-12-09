// SPDX-License-Identifier: MIT
import type { AsyncTimeoutSwitch } from "./events.ts";

/** Successful saves report null, although the client API declaration omits null. */
const NO_ERROR_INFO = null as unknown as object;

/** Arguments of the OnLoad and data OnLoad events. */
export class FakeLoadEventArgs implements Xrm.Events.LoadEventArgumentsAsync {
  public constructor(
    private readonly state: XrmEnum.FormDataLoadState,
    private readonly timeoutSwitch: AsyncTimeoutSwitch,
  ) {}

  public getDataLoadState(): XrmEnum.FormDataLoadState {
    return this.state;
  }

  public disableAsyncTimeout(): void {
    this.timeoutSwitch.disable();
  }
}

/** Arguments of the OnSave event. */
export class FakeSaveEventArgs implements Xrm.Events.SaveEventArgumentsAsync {
  private prevented = false;
  private preventedOnError = false;

  public constructor(
    private readonly saveMode: XrmEnum.SaveMode,
    private readonly timeoutSwitch: AsyncTimeoutSwitch,
  ) {}

  public getSaveMode(): XrmEnum.SaveMode {
    return this.saveMode;
  }

  public preventDefault(): void {
    this.prevented = true;
  }

  public isDefaultPrevented(): boolean {
    return this.prevented;
  }

  public preventDefaultOnError(): void {
    this.preventedOnError = true;
  }

  /** Whether a handler asked to cancel the save if a handler fails. */
  public isPreventedOnError(): boolean {
    return this.preventedOnError;
  }

  public disableAsyncTimeout(): void {
    this.timeoutSwitch.disable();
  }
}

/** Arguments of the OnPostSave event. */
export class FakePostSaveEventArgs implements Xrm.Events.PostSaveEventArguments {
  public constructor(
    private readonly reference: Xrm.LookupValue,
    private readonly errorInfo: object | null,
  ) {}

  public getEntityReference(): Xrm.LookupValue {
    return this.reference;
  }

  public getIsSaveSuccess(): boolean {
    return this.errorInfo === null;
  }

  /** Error details of a failed save; null after a successful save. */
  public getSaveErrorInfo(): object {
    return this.errorInfo ?? NO_ERROR_INFO;
  }
}
