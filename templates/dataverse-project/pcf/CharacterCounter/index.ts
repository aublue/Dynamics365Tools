// SPDX-License-Identifier: MIT
import { createContainer } from "@d365tools/di";
import { D365Error, D365Exception } from "@d365tools/errors";
import { Translator, createCatalog } from "@d365tools/i18n";
import { CounterPresenter } from "./counter-presenter.ts";
import { CounterService } from "./counter-service.ts";
import { CounterView } from "./counter-view.ts";
import type { IInputs, IOutputs } from "./generated/ManifestTypes.d.ts";
import { PcfLanguageProvider } from "./language.ts";
import { characterCounterMessages, characterCounter_hostMissing } from "./messages.ts";
import { CounterTokens } from "./tokens.ts";

/**
 * Entry point of the control: wires the dependencies and hands the platform's values to the presenter.
 * It holds no logic of its own.
 */
export class CharacterCounter implements ComponentFramework.StandardControl<IInputs, IOutputs> {
  private presenter: CounterPresenter | undefined;

  init(
    context: ComponentFramework.Context<IInputs>,
    notifyOutputChanged?: () => void,
    _state?: ComponentFramework.Dictionary,
    container?: HTMLDivElement,
  ): void {
    if (notifyOutputChanged === undefined || container === undefined) {
      throw new D365Exception(new D365Error(characterCounter_hostMissing.key));
    }
    const translator = new Translator(
      createCatalog(characterCounterMessages),
      new PcfLanguageProvider(context.userSettings),
    );
    this.presenter = createContainer()
      .useValue(CounterTokens.Translator, translator)
      .useValue(CounterTokens.View, new CounterView(container))
      .useValue(CounterTokens.NotifyOutputChanged, notifyOutputChanged)
      .useClass(CounterService, CounterService)
      .useClass(CounterPresenter, CounterPresenter)
      .resolve(CounterPresenter);
  }

  updateView(context: ComponentFramework.Context<IInputs>): void {
    this.presenter?.update({
      text: context.parameters.value.raw,
      limit: context.parameters.maxLength.raw,
      disabled: context.mode.isControlDisabled,
      visible: context.mode.isVisible,
    });
  }

  getOutputs(): IOutputs {
    return { value: this.presenter?.value ?? "" };
  }

  destroy(): void {
    this.presenter?.destroy();
    this.presenter = undefined;
  }
}
