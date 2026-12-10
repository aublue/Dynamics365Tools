// SPDX-License-Identifier: MIT

using System;
using System.ServiceModel;
using D365Tools.Testing.Data.Storage;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;

namespace D365Tools.Testing.Data.Requests;

/// <summary><c>ExecuteMultiple</c> and <c>ExecuteTransaction</c>; the inner requests run through the same dispatcher.</summary>
internal sealed class BatchMessageHandlers(RequestDispatcher dispatcher, RowStore store)
{
    public void Register()
    {
        dispatcher.AddBuiltIn("ExecuteMultiple", request => ExecuteMultiple(RequestDispatcher.As<ExecuteMultipleRequest>(request)));
        dispatcher.AddBuiltIn("ExecuteTransaction", request => ExecuteTransaction(RequestDispatcher.As<ExecuteTransactionRequest>(request)));
    }

    private ExecuteMultipleResponse ExecuteMultiple(ExecuteMultipleRequest request)
    {
        var settings = request.Settings ?? new ExecuteMultipleSettings();
        var items = new ExecuteMultipleResponseItemCollection();
        var faulted = false;
        for (var index = 0; index < request.Requests.Count; index++)
        {
            var item = Run(request.Requests[index], index);
            faulted |= item.Fault is not null;
            if (item.Fault is not null || settings.ReturnResponses)
            {
                items.Add(item);
            }

            if (item.Fault is not null && !settings.ContinueOnError)
            {
                break;
            }
        }

        var response = new ExecuteMultipleResponse();
        response.Results["Responses"] = items;
        response.Results["IsFaulted"] = faulted;
        return response;
    }

    private ExecuteMultipleResponseItem Run(OrganizationRequest request, int index)
    {
        try
        {
            return new ExecuteMultipleResponseItem { RequestIndex = index, Response = dispatcher.Dispatch(request) };
        }
        catch (FaultException<OrganizationServiceFault> fault)
        {
            return new ExecuteMultipleResponseItem { RequestIndex = index, Fault = fault.Detail };
        }
    }

    private ExecuteTransactionResponse ExecuteTransaction(ExecuteTransactionRequest request)
    {
        var snapshot = store.Snapshot();
        var responses = new OrganizationResponseCollection();
        for (var index = 0; index < request.Requests.Count; index++)
        {
            try
            {
                responses.Add(dispatcher.Dispatch(request.Requests[index]));
            }
            catch (FaultException<OrganizationServiceFault> fault)
            {
                store.Restore(snapshot);
                throw TransactionFault(fault, index);
            }
            catch
            {
                store.Restore(snapshot);
                throw;
            }
        }

        var response = new ExecuteTransactionResponse();
        response.Results["Responses"] = request.ReturnResponses == true ? responses : new OrganizationResponseCollection();
        return response;
    }

    private static FaultException<OrganizationServiceFault> TransactionFault(FaultException<OrganizationServiceFault> inner, int index)
    {
        var detail = new ExecuteTransactionFault
        {
            ErrorCode = inner.Detail.ErrorCode,
            Message = inner.Detail.Message,
            FaultedRequestIndex = index,
        };
        return new FaultException<OrganizationServiceFault>(detail, new FaultReason(inner.Detail.Message));
    }
}
