// SPDX-License-Identifier: MIT
import { describe, expectTypeOf, it } from "vitest";
import type {
  FakeAttribute,
  FakeControl,
  FakeData,
  FakeEntity,
  FakeEventContext,
  FakeFormContext,
  FakeGridControl,
  FakeLoadEventArgs,
  FakeNavigation,
  FakeSaveEventArgs,
  FakeSection,
  FakeTab,
  FakeUi,
  FakeUtility,
  FakeWebApi,
  FakeXrm,
} from "../src/index.ts";

/** Compile-time checks: the fakes can be passed wherever the client API types are expected. */
describe("client API type compatibility", () => {
  it("form parts are assignable to their client API types", () => {
    expectTypeOf<FakeFormContext>().toExtend<Xrm.FormContext>();
    expectTypeOf<FakeData>().toExtend<Xrm.Data>();
    expectTypeOf<FakeUi>().toExtend<Xrm.Ui>();
    expectTypeOf<FakeEntity>().toExtend<Xrm.Entity>();
    expectTypeOf<FakeAttribute>().toExtend<Xrm.Attributes.Attribute>();
    expectTypeOf<FakeControl>().toExtend<Xrm.Controls.StandardControl>();
    expectTypeOf<FakeGridControl>().toExtend<Xrm.Controls.GridControl>();
    expectTypeOf<FakeTab>().toExtend<Xrm.Controls.Tab>();
    expectTypeOf<FakeSection>().toExtend<Xrm.Controls.Section>();
  });

  it("event contexts are assignable to the handler context types", () => {
    expectTypeOf<FakeEventContext>().toExtend<Xrm.Events.EventContext>();
    expectTypeOf<
      FakeEventContext<FakeLoadEventArgs>
    >().toExtend<Xrm.Events.LoadEventContextAsync>();
    expectTypeOf<
      FakeEventContext<FakeSaveEventArgs>
    >().toExtend<Xrm.Events.SaveEventContextAsync>();
  });

  it("the Xrm namespace fakes are assignable to their client API types", () => {
    expectTypeOf<FakeXrm>().toExtend<Xrm.XrmStatic>();
    expectTypeOf<FakeWebApi>().toExtend<Xrm.WebApi>();
    expectTypeOf<FakeNavigation>().toExtend<Xrm.Navigation>();
    expectTypeOf<FakeUtility>().toExtend<Xrm.Utility>();
  });
});
