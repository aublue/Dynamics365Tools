// SPDX-License-Identifier: MIT
import { createContainer } from "@d365tools/di";
import { D365Error, D365Exception } from "@d365tools/errors";
import { Translator, createCatalog } from "@d365tools/i18n";
import type { IInputs, IOutputs } from "./generated/ManifestTypes.d.ts";
import { PcfLanguageProvider } from "./language.ts";
import { %%Camel%%Messages, %%Camel%%_hostMissing } from "./messages.ts";
import { %%Name%%Service } from "./service.ts";
import { %%Name%%Tokens } from "./tokens.ts";

/**
 * Entry point of the control: wires the dependencies and hands the platform's values to the service.
 * It holds no logic of its own.
 */
export class %%Name%% implements ComponentFramework.StandardControl<IInputs, IOutputs> {
  private service: %%Name%%Service | undefined;
  private container: HTMLDivElement | undefined;
  private text = "";

  init(
    context: ComponentFramework.Context<IInputs>,
    _notifyOutputChanged?: () => void,
    _state?: ComponentFramework.Dictionary,
    container?: HTMLDivElement,
  ): void {
    if (container === undefined) {
      throw new D365Exception(new D365Error(%%Camel%%_hostMissing.key));
    }
    const translator = new Translator(
      createCatalog(%%Camel%%Messages),
      new PcfLanguageProvider(context.userSettings),
    );
    this.container = container;
    this.service = createContainer()
      .useValue(%%Name%%Tokens.Translator, translator)
      .useClass(%%Name%%Service, %%Name%%Service)
      .resolve(%%Name%%Service);
  }

  updateView(context: ComponentFramework.Context<IInputs>): void {
    this.text = context.parameters.value.raw ?? "";
    if (this.container !== undefined && this.service !== undefined) {
      this.container.textContent = this.service.summarize(this.text);
    }
  }

  getOutputs(): IOutputs {
    return { value: this.text };
  }

  destroy(): void {
    this.container?.replaceChildren();
    this.container = undefined;
    this.service = undefined;
  }
}
