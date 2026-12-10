// SPDX-License-Identifier: AGPL-3.0-only
// Uses the generated early-bound TypeScript the way form scripts and Web API code do. The root typecheck
// compiles this file against the expected output and the form runtime; every @ts-expect-error line is a usage
// that the generated types must reject.
import {
  on,
  type FieldEventContext,
  type FieldHandlers,
  type IOnChange,
  type IOnLoad,
  type LoadEventContext,
  type SubgridEventContext,
  type SubgridHandlers,
  type TabEventContext,
  type TabHandlers,
} from "@d365tools/form-runtime";
import { type ILogger } from "@d365tools/logging";
import {
  Account,
  AccountMainForm,
  AccountQuickCreateForm,
  Acme_priority,
  Acme_projecttag,
  Contact,
  type AccountRow,
  type Acme_ProjectRow,
} from "../../../../tools/D365Tools.Generators.Tests/Expected/earlybound/generated/earlybound-ts/index.ts";

export class AccountScript implements IOnLoad<AccountMainForm>, IOnChange<AccountMainForm> {
  static readonly scriptName = "AccountScript";

  constructor(readonly logger: ILogger) {}

  /** Handler lists accept the columns on the form, taken from the table constants. */
  readonly onChange: FieldHandlers<AccountMainForm> = [
    on([Account.Fields.Name, Account.Fields.Acme_Priority], this.changed),
    // @ts-expect-error -- the exchange rate is a column of the table but not on the form.
    on([Account.Fields.ExchangeRate], this.changed),
  ];

  readonly onTabStateChange: TabHandlers<AccountMainForm> = [
    on([AccountMainForm.Tabs.DETAILS_TAB], this.tabChanged),
    // @ts-expect-error -- tabs of another form are not accepted.
    on([AccountQuickCreateForm.Tabs.Tab_1], this.tabChanged),
  ];

  readonly onSubgridLoad: SubgridHandlers<AccountMainForm> = [
    on([AccountMainForm.Controls.Contacts], this.gridLoaded),
    // @ts-expect-error -- a column control is not a subgrid.
    on([AccountMainForm.Controls.Name], this.gridLoaded),
  ];

  onLoad(context: LoadEventContext<AccountMainForm>): void {
    const form = context.formContext;
    const name: Xrm.Attributes.StringAttribute | null = form.getAttribute(Account.Fields.Name);
    const priority = form.getAttribute(Account.Fields.Acme_Priority);
    priority?.setValue(Acme_priority.High);
    // @ts-expect-error -- choice attributes only take values of their choice.
    priority?.setValue(Acme_projecttag.Internal_2);
    const owner: Xrm.Controls.LookupControl | null = form.getControl(
      AccountMainForm.Controls.Header_ownerid,
    );
    const grid: Xrm.Controls.GridControl | null = form.getControl(
      AccountMainForm.Controls.Contacts,
    );
    const all: Xrm.Attributes.Attribute[] = form.getAttribute();
    // @ts-expect-error -- the exchange rate is not on the form.
    form.getAttribute(Account.Fields.ExchangeRate);
    // @ts-expect-error -- columns of other tables are not on the form.
    form.getAttribute(Contact.Fields.FullName);
    // @ts-expect-error -- a name attribute is not a number attribute.
    const wrong: Xrm.Attributes.NumberAttribute | null = form.getAttribute(Account.Fields.Name);
    form.ui.tabs.get(AccountMainForm.Tabs.SUMMARY_TAB)?.setVisible(true);
    this.logger.debug(Account.EntitySetName, { name, owner, grid, all, wrong });
  }

  changed(context: FieldEventContext<AccountMainForm>): void {
    this.logger.debug(context.name);
  }

  tabChanged(context: TabEventContext<AccountMainForm>): void {
    this.logger.debug(context.name);
  }

  gridLoaded(context: SubgridEventContext<AccountMainForm>): void {
    this.logger.debug(context.name);
  }
}

/** Web API rows use the JSON names and types; lookups appear as _<column>_value. */
export function describe(row: AccountRow, project: Acme_ProjectRow): string {
  const priority: Acme_priority | null | undefined = row.acme_priority;
  const contact: string | null | undefined = row._primarycontactid_value;
  // @ts-expect-error -- lookups are not returned under their logical name.
  const lookup: unknown = row.primarycontactid;
  // Multi-select choices arrive as a comma-separated string.
  const tags: string | null | undefined = project.acme_tags;
  return [
    priority,
    contact,
    lookup,
    tags,
    Account.NavigationProperties.Account_primary_contact,
  ].join();
}
