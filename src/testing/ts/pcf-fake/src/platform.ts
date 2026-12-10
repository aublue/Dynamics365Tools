// SPDX-License-Identifier: MIT
import { unsupported } from "./errors.ts";

/** `context.factory`: counts `requestRender` calls; the popup service is not implemented. */
export class FakeFactory implements ComponentFramework.Factory {
  private renders = 0;

  /** Number of `requestRender` calls so far. */
  public get renderRequests(): number {
    return this.renders;
  }

  public requestRender(): void {
    this.renders += 1;
  }

  public getPopupService(): ComponentFramework.FactoryApi.Popup.PopupService {
    return unsupported("factory.getPopupService");
  }
}

/** Initial values of `context.client`. */
export interface ClientSpec {
  readonly client?: string;
  readonly formFactor?: number;
  readonly isOffline?: boolean;
  readonly isNetworkAvailable?: boolean;
}

/** `context.client`: a web client that is online unless the spec says otherwise. */
export class FakeClient implements ComponentFramework.Client {
  public disableScroll = false;

  public constructor(private readonly spec: ClientSpec = {}) {}

  public getClient(): string {
    return this.spec.client ?? "Web";
  }

  /** 1 = desktop, 2 = tablet, 3 = phone unless the spec sets another value. */
  public getFormFactor(): number {
    return this.spec.formFactor ?? 1;
  }

  public isOffline(): boolean {
    return this.spec.isOffline ?? false;
  }

  public isNetworkAvailable(): boolean {
    return this.spec.isNetworkAvailable ?? true;
  }
}

/** `context.device`: every member throws. */
export class FakeDevice implements ComponentFramework.Device {
  public captureAudio(): Promise<ComponentFramework.FileObject> {
    return unsupported("device.captureAudio");
  }

  public captureImage(): Promise<ComponentFramework.FileObject> {
    return unsupported("device.captureImage");
  }

  public captureVideo(): Promise<ComponentFramework.FileObject> {
    return unsupported("device.captureVideo");
  }

  public getBarcodeValue(): Promise<string> {
    return unsupported("device.getBarcodeValue");
  }

  public getCurrentPosition(): Promise<ComponentFramework.DeviceApi.Position> {
    return unsupported("device.getCurrentPosition");
  }

  public pickFile(): Promise<ComponentFramework.FileObject[]> {
    return unsupported("device.pickFile");
  }
}

/** `context.copilot`: every member throws. */
export class FakeCopilot implements ComponentFramework.Copilot {
  public executeEvent(): Promise<ComponentFramework.MCSResponse[]> {
    return unsupported("copilot.executeEvent");
  }

  public executePrompt(): Promise<ComponentFramework.MCSResponse[]> {
    return unsupported("copilot.executePrompt");
  }
}
