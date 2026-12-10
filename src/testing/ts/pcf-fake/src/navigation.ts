// SPDX-License-Identifier: MIT
import { PcfFakeError, type RecordedCall } from "./errors.ts";

type NavigationMethod = keyof ComponentFramework.Navigation;

/**
 * `context.navigation` recorder. Every call is recorded; dialogs resolve immediately. Confirm dialogs
 * answer with scripted answers and reject when none is left, so an unplanned dialog fails the test.
 */
export class FakeNavigation implements ComponentFramework.Navigation {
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
  public answerConfirmDialogs(...answers: readonly boolean[]): this {
    this.confirmAnswers.push(...answers);
    return this;
  }

  public openAlertDialog(
    alertStrings: ComponentFramework.NavigationApi.AlertDialogStrings,
    options?: ComponentFramework.NavigationApi.AlertDialogOptions,
  ): Promise<void> {
    this.record("openAlertDialog", alertStrings, options);
    return Promise.resolve();
  }

  public openConfirmDialog(
    confirmStrings: ComponentFramework.NavigationApi.ConfirmDialogStrings,
    options?: ComponentFramework.NavigationApi.ConfirmDialogOptions,
  ): Promise<ComponentFramework.NavigationApi.ConfirmDialogResponse> {
    this.record("openConfirmDialog", confirmStrings, options);
    const confirmed = this.confirmAnswers.shift();
    return confirmed === undefined
      ? Promise.reject(
          new PcfFakeError(
            `A confirm dialog ('${confirmStrings.text}') was opened without a scripted answer; call answerConfirmDialogs first.`,
          ),
        )
      : Promise.resolve({ confirmed });
  }

  public openErrorDialog(
    options: ComponentFramework.NavigationApi.ErrorDialogOptions,
  ): Promise<void> {
    this.record("openErrorDialog", options);
    return Promise.resolve();
  }

  public openFile(
    file: ComponentFramework.FileObject,
    options?: ComponentFramework.NavigationApi.OpenFileOptions,
  ): Promise<void> {
    this.record("openFile", file, options);
    return Promise.resolve();
  }

  public openForm(
    options: ComponentFramework.NavigationApi.EntityFormOptions,
    parameters?: Record<string, string>,
  ): Promise<ComponentFramework.NavigationApi.OpenFormSuccessResponse> {
    this.record("openForm", options, parameters);
    return Promise.resolve({ savedEntityReference: [] });
  }

  public openUrl(url: string, options?: ComponentFramework.NavigationApi.OpenUrlOptions): void {
    this.record("openUrl", url, options);
  }

  public openWebResource(
    name: string,
    options?: ComponentFramework.NavigationApi.OpenWebResourceOptions,
    data?: string,
  ): void {
    this.record("openWebResource", name, options, data);
  }

  private record(method: NavigationMethod, ...args: unknown[]): void {
    // Trailing optional arguments that were not passed are dropped to keep assertions short.
    const passed = args.map((arg) => arg !== undefined).lastIndexOf(true) + 1;
    this.log.push({ method, args: args.slice(0, passed) });
  }
}
