// SPDX-License-Identifier: MIT
import { XrmFakeError, partialFake } from "./errors.ts";
import { XrmFakePromise } from "./promise.ts";

/** A recorded call of a navigation or utility method. */
export interface RecordedCall<TMethod extends string = string> {
  readonly method: TMethod;
  readonly args: readonly unknown[];
}

type NavigationMethod = keyof Xrm.Navigation;

/**
 * `Xrm.Navigation` stub. Every call is recorded; dialogs resolve immediately. Confirm dialogs answer
 * with scripted answers and throw when none is left, so a test never passes on an unplanned dialog.
 */
export class FakeNavigation implements Xrm.Navigation {
  private readonly log: RecordedCall<NavigationMethod>[] = [];
  private readonly confirmAnswers: boolean[] = [];

  /** All calls in order. */
  public get calls(): readonly RecordedCall<NavigationMethod>[] {
    return [...this.log];
  }

  /** Arguments of every call of one method. */
  public callsOf(method: NavigationMethod): readonly (readonly unknown[])[] {
    return this.log.filter((call) => call.method === method).map((call) => call.args);
  }

  /** Queues answers for upcoming confirm dialogs (true = confirmed). */
  public answerConfirmDialogs(...answers: readonly boolean[]): void {
    this.confirmAnswers.push(...answers);
  }

  public openAlertDialog(
    alertStrings: Xrm.Navigation.AlertStrings,
    alertOptions?: Xrm.Navigation.DialogSizeOptions,
  ): XrmFakePromise<undefined> {
    this.record("openAlertDialog", alertStrings, alertOptions);
    return XrmFakePromise.resolve(undefined);
  }

  public openConfirmDialog(
    confirmStrings: Xrm.Navigation.ConfirmStrings,
    confirmOptions?: Xrm.Navigation.DialogSizeOptions,
  ): XrmFakePromise<Xrm.Navigation.ConfirmResult> {
    this.record("openConfirmDialog", confirmStrings, confirmOptions);
    const confirmed = this.confirmAnswers.shift();
    if (confirmed === undefined) {
      return XrmFakePromise.reject(
        new XrmFakeError(
          `A confirm dialog ('${confirmStrings.text}') was opened without a scripted answer; call answerConfirmDialogs first.`,
        ),
      );
    }
    return XrmFakePromise.resolve({ confirmed });
  }

  public openErrorDialog(
    errorOptions: Xrm.Navigation.ErrorDialogOptions,
  ): XrmFakePromise<undefined> {
    this.record("openErrorDialog", errorOptions);
    return XrmFakePromise.resolve(undefined);
  }

  public openForm(
    entityFormOptions: Xrm.Navigation.EntityFormOptions,
    formParameters?: Xrm.Utility.OpenParameters,
  ): XrmFakePromise<Xrm.Navigation.OpenFormResult> {
    this.record("openForm", entityFormOptions, formParameters);
    return XrmFakePromise.resolve({ savedEntityReference: [] });
  }

  public navigateTo(
    pageInput: Parameters<Xrm.Navigation["navigateTo"]>[0],
    navigationOptions?: Xrm.Navigation.NavigationOptions,
  ): XrmFakePromise<undefined> {
    this.record("navigateTo", pageInput, navigationOptions);
    return XrmFakePromise.resolve(undefined);
  }

  public openFile(
    file: Xrm.Navigation.FileDetails,
    openFileOptions?: Xrm.Navigation.OpenFileOptions,
  ): void {
    this.record("openFile", file, openFileOptions);
  }

  public openUrl(url: string, openUrlOptions?: Xrm.Navigation.DialogSizeOptions): void {
    this.record("openUrl", url, openUrlOptions);
  }

  public openWebResource(
    webResourceName: string,
    windowOptions?: Xrm.Navigation.OpenWebresourceOptions,
    data?: string,
  ): void {
    this.record("openWebResource", webResourceName, windowOptions, data);
  }

  private record(method: NavigationMethod, ...args: unknown[]): void {
    // Trailing optional arguments that were not passed are dropped to keep assertions short.
    const passed = args.map((arg) => arg !== undefined).lastIndexOf(true) + 1;
    this.log.push({ method, args: args.slice(0, passed) });
  }
}

/** Test-facing members of the `Xrm.Utility` stub. */
export class FakeUtilityState {
  private progressMessage: string | null = null;
  private readonly log: RecordedCall<"showProgressIndicator" | "closeProgressIndicator">[] = [];

  public constructor(private readonly globalContext: Xrm.GlobalContext) {}

  public getGlobalContext(): Xrm.GlobalContext {
    return this.globalContext;
  }

  public showProgressIndicator(message: string): void {
    this.progressMessage = message;
    this.log.push({ method: "showProgressIndicator", args: [message] });
  }

  public closeProgressIndicator(): void {
    this.progressMessage = null;
    this.log.push({ method: "closeProgressIndicator", args: [] });
  }

  /** Message of the progress indicator currently shown, or null. */
  public get progressIndicator(): string | null {
    return this.progressMessage;
  }

  /** Progress indicator calls in order. */
  public get calls(): readonly RecordedCall[] {
    return [...this.log];
  }
}

/** `Xrm.Utility` stub; members other than the progress indicator and global context throw. */
export type FakeUtility = FakeUtilityState & Xrm.Utility;

export function createUtility(globalContext: Xrm.GlobalContext): FakeUtility {
  return partialFake<FakeUtility>("Xrm.Utility", new FakeUtilityState(globalContext));
}
