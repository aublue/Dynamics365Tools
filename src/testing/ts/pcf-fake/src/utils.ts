// SPDX-License-Identifier: MIT
import { PcfFakeError, type RecordedCall } from "./errors.ts";

type PrivilegeType = ComponentFramework.PropertyHelper.Types.PrivilegeType;
type PrivilegeDepth = ComponentFramework.PropertyHelper.Types.PrivilegeDepth;
type UtilsMethod = "getEntityMetadata" | "hasEntityPrivilege" | "lookupObjects";

function privilegeKey(entity: string, type: PrivilegeType, depth: PrivilegeDepth): string {
  return `${entity}|${String(type)}|${String(depth)}`;
}

/**
 * `context.utils`. Entity metadata and privileges are scripted by the test; the lookup dialog answers
 * with scripted selections and rejects when none is left, so an unplanned dialog fails the test.
 * Privileges match exactly: a grant for one depth does not imply the others.
 */
export class FakeUtils implements ComponentFramework.Utility {
  private readonly privileges = new Set<string>();
  private readonly metadata = new Map<string, ComponentFramework.PropertyHelper.EntityMetadata>();
  private readonly lookupAnswers: ComponentFramework.LookupValue[][] = [];
  private readonly log: RecordedCall<UtilsMethod>[] = [];

  /** All calls in order. */
  public get calls(): readonly RecordedCall<UtilsMethod>[] {
    return [...this.log];
  }

  /** Grants a privilege for `hasEntityPrivilege`. */
  public grantPrivilege(entity: string, type: PrivilegeType, depth: PrivilegeDepth): this {
    this.privileges.add(privilegeKey(entity, type, depth));
    return this;
  }

  /** Sets the metadata `getEntityMetadata` returns for a table. */
  public setEntityMetadata(
    entity: string,
    metadata: ComponentFramework.PropertyHelper.EntityMetadata,
  ): this {
    this.metadata.set(entity, metadata);
    return this;
  }

  /** Queues the selections of upcoming lookup dialogs. */
  public answerLookups(...selections: readonly ComponentFramework.LookupValue[][]): this {
    this.lookupAnswers.push(...selections);
    return this;
  }

  public hasEntityPrivilege(
    entityTypeName: string,
    privilegeType: PrivilegeType,
    privilegeDepth: PrivilegeDepth,
  ): boolean {
    this.log.push({
      method: "hasEntityPrivilege",
      args: [entityTypeName, privilegeType, privilegeDepth],
    });
    return this.privileges.has(privilegeKey(entityTypeName, privilegeType, privilegeDepth));
  }

  public getEntityMetadata(
    entityName: string,
    attributes?: string[],
  ): Promise<ComponentFramework.PropertyHelper.EntityMetadata> {
    this.log.push({ method: "getEntityMetadata", args: [entityName, attributes] });
    const found = this.metadata.get(entityName);
    return found === undefined
      ? Promise.reject(new PcfFakeError(`No metadata is set for table '${entityName}'.`))
      : Promise.resolve(found);
  }

  public lookupObjects(
    lookupOptions: ComponentFramework.UtilityApi.LookupOptions,
  ): Promise<ComponentFramework.LookupValue[]> {
    this.log.push({ method: "lookupObjects", args: [lookupOptions] });
    const answer = this.lookupAnswers.shift();
    return answer === undefined
      ? Promise.reject(
          new PcfFakeError(
            "A lookup dialog was opened without a scripted answer; call answerLookups first.",
          ),
        )
      : Promise.resolve(answer);
  }
}
