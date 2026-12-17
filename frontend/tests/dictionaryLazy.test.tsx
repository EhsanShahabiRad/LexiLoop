import { act, fireEvent, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import { useRef, useState } from "react";
import { beforeEach, expect, it, vi } from "vitest";
import { useDictionaryDetails } from "../src/features/dictionary/hooks/useDictionaryDetails";
import type { DictionaryDetailsRequest, DictionaryResolutionResultDto } from "../src/api/types";
import { fixtureClient, result, user } from "./workspaceFixtures";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";

const request: DictionaryDetailsRequest = { wordLexemeId: "lexeme-a",wordSenseId:"sense-a",referenceLanguage:"en",component:"sense_details",selector:null };
const setup = (client=fixtureClient()) => renderHook(() => {
  const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(structuredClone(result));
  const details=useDictionaryDetails(client,epoch,setValue);
  return {...details,value,epoch};
});
beforeEach(async()=>{await i18n.changeLanguage("en");});

it("keeps accepted partial meanings usable while sibling meanings await review without automatic calls",async()=>{
  const client=fixtureClient();const partial=structuredClone(result);
  partial.corePage={operationId:"partial-root",membershipRevision:1,nextPageNumber:3,hasMore:false,
    coverageStatus:"partial",reasonCode:"pending_review"};
  vi.spyOn(client,"resolveDictionary").mockResolvedValue(partial);
  const more=vi.spyOn(client,"continueDictionaryCore");const details=vi.spyOn(client,"requestDictionaryDetails");
  const save=vi.spyOn(client,"saveMeaning");
  render(<ThemeProvider><App user={user} client={client} onSignOut={()=>{}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");fireEvent.change(screen.getByLabelText("Text"),{target:{value:"gehen"}});
  fireEvent.click(screen.getByRole("button",{name:"Search"}));
  await screen.findByText("More meanings need review. You can keep using the current results.");
  expect(screen.getByText(partial.matches[0].lexeme.senses[0].translations[0].translationText)).toBeTruthy();
  expect(more).not.toHaveBeenCalled();expect(details).not.toHaveBeenCalled();expect(save).not.toHaveBeenCalled();
  expect(screen.queryByRole("button",{name:"Save"})).toBeNull();
});

it("does not fetch details on render and reuses a ready selected sense",async()=>{
  const client=fixtureClient();const original=client.requestDictionaryDetails;
  const fetch=vi.spyOn(client,"requestDictionaryDetails").mockImplementation(async body=>{
    const response=await original(body);
    response.match!.lexeme.senses[0].translations[0].referenceDefinition={languageCode:"en",text:"to move on foot"};
    response.match!.lexeme.senses[0].translations[0].referenceDefinitionStatus="ready";
    return response;
  });const hook=setup(client);
  expect(fetch).not.toHaveBeenCalled();
  await act(async()=>{await hook.result.current.loadDetails(request);});
  expect(fetch).toHaveBeenCalledTimes(1);expect(fetch.mock.calls[0][0]).toEqual(request);
  await act(async()=>{await hook.result.current.loadDetails(request);});
  expect(fetch).toHaveBeenCalledTimes(1);
});

it("deduplicates concurrent opens and rejects another sense in a provider patch",async()=>{
  const client=fixtureClient();let finish!: (value:Awaited<ReturnType<typeof client.requestDictionaryDetails>>)=>void;
  const fetch=vi.spyOn(client,"requestDictionaryDetails").mockImplementation(()=>new Promise(resolve=>{finish=resolve;}));
  const hook=setup(client);let pending!:Promise<void>;
  act(()=>{pending=hook.result.current.loadDetails(request);void hook.result.current.loadDetails(request);});
  expect(fetch).toHaveBeenCalledTimes(1);
  await act(async()=>{finish({status:"ready",...request,requestId:null,reasonCode:null,match:{...result.matches[0],lexeme:{...result.matches[0].lexeme,
    senses:[{...result.matches[0].lexeme.senses[0],id:"another-sense"}]}}});await pending;});
  expect(Object.values(hook.result.current.detailStates)[0].status).toBe("unavailable");
  expect(hook.result.current.value?.matches[0].lexeme.senses[0].id).toBe("sense-a");
});

it("ignores a response after the search or account epoch changes",async()=>{
  const client=fixtureClient();const original=client.requestDictionaryDetails;let release!:()=>void;
  client.requestDictionaryDetails=async r=>{await new Promise<void>(resolve=>{release=resolve;});return original(r);};
  const hook=setup(client);let pending!:Promise<void>;
  act(()=>{pending=hook.result.current.loadDetails(request);});
  act(()=>{hook.result.current.epoch.current++;hook.result.current.resetDetails();});
  await act(async()=>{release();await pending;});
  expect(hook.result.current.detailStates).toEqual({});
});

it("keeps already loaded notes and relations when another core page arrives",async()=>{
  const client=fixtureClient();const initial=structuredClone(result);
  initial.corePage={operationId:"root",membershipRevision:1,nextPageNumber:2,hasMore:true,coverageStatus:"partial",reasonCode:null};
  const next=structuredClone(initial);next.corePage!.hasMore=false;
  next.matches[0].lexeme.lexicalRelations=[];next.matches[0].lexeme.senses[0].translations[0].usageNote=null;
  const more=vi.spyOn(client,"continueDictionaryCore").mockResolvedValue(next);
  const hook=renderHook(()=>{
    const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(initial);
    return {...useDictionaryDetails(client,epoch,setValue),value};
  });
  await act(async()=>{await hook.result.current.loadDetails(request);});
  await act(async()=>{await hook.result.current.loadMore(hook.result.current.value!);});
  expect(more).toHaveBeenCalledTimes(1);
  expect(hook.result.current.value!.matches[0].lexeme.senses[0].translations[0].usageNote).toBe("movement");
  expect(hook.result.current.value!.matches[0].lexeme.lexicalRelations!.some(r=>r.targetText==="laufen")).toBe(true);
});

it("loads meaning details only through explicit summary selection",async()=>{
  const client=fixtureClient();const fetch=vi.spyOn(client,"requestDictionaryDetails");
  render(<ThemeProvider><App user={user} client={client} onSignOut={()=>{}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");fireEvent.change(screen.getByLabelText("Text"),{target:{value:"gehen"}});
  fireEvent.click(screen.getByRole("button",{name:"Search"}));await screen.findByText("Dictionary lookup completed");
  const card=screen.getByRole("region",{name:"Verb"});
  expect(fetch).not.toHaveBeenCalled();
  fireEvent.click(within(card).getByRole("button", { name: /^Open details for / }));
  await waitFor(()=>expect(fetch).toHaveBeenCalledTimes(1));
  expect(within(card).getAllByRole("button")).toHaveLength(1);
});

function infinitiveResult(): DictionaryResolutionResultDto {
  const response=structuredClone(result);
  response.queryText="erreichst";
  const match=response.matches[0];match.matchedText="erreichst";match.matchedFormIds=["form-erreichst"];
  match.word={...match.word,id:"word-erreichen",text:"erreichen",normalizedText:"erreichen"};
  match.lexeme={...match.lexeme,id:"lexeme-erreichen",grammarProfiles:[],pronunciations:[],lexicalRelations:[],examples:[],
    forms:[{...match.lexeme.forms[0],id:"form-erreichst",formText:"erreichst",normalizedFormText:"erreichst",grammaticalPerson:"second"}],
    senses:[{...match.lexeme.senses[0],id:"sense-erreichen",definitionText:"an ein Ziel gelangen",usageNote:null,examples:[],
      translations:[{...match.lexeme.senses[0].translations[0],id:"translation-reach",translationText:"reach",normalizedTranslationText:"reach",usageNote:null}]}]};
  return response;
}

it("shows a cold inflected search as loading, then its canonical infinitive without eager details or saving",async()=>{
  const client=fixtureClient();let release!: (value:DictionaryResolutionResultDto)=>void;
  const resolve=vi.spyOn(client,"resolveDictionary").mockImplementation(()=>new Promise(done=>{release=done;}));
  const details=vi.spyOn(client,"requestDictionaryDetails");const save=vi.spyOn(client,"saveMeaning");
  render(<ThemeProvider><App user={user} client={client} onSignOut={()=>{}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");fireEvent.change(screen.getByLabelText("Text"),{target:{value:"erreichst"}});
  fireEvent.click(screen.getByRole("button",{name:"Search"}));
  expect(await screen.findByText("Looking up the word and its meanings. New entries can take a little longer...")).toBeTruthy();
  expect(screen.queryByRole("heading",{name:"erreichen"})).toBeNull();
  expect(resolve).toHaveBeenCalledTimes(1);expect(resolve.mock.calls[0][0]).toEqual({text:"erreichst",queryLanguage:"de",learningLanguage:"de",referenceLanguage:"en"});
  await act(async()=>{release(infinitiveResult());});
  expect(await screen.findByRole("heading",{name:"erreichen"})).toBeTruthy();
  expect(screen.getByText("erreichst is a form of erreichen.")).toBeTruthy();expect(screen.getByText("reach",{selector:"strong > bdi"})).toBeTruthy();
  expect(screen.queryByRole("region",{name:"Recent searches"})).toBeNull();
  expect(details).not.toHaveBeenCalled();expect(save).not.toHaveBeenCalled();
  client.resolveDictionary=async()=>infinitiveResult();fireEvent.click(screen.getByRole("button",{name:"Search"}));
  await screen.findByText("Dictionary lookup completed");expect(details).not.toHaveBeenCalled();
});

it("never reports unavailable core as a completed lookup and supports a user retry",async()=>{
  const client=fixtureClient();vi.spyOn(client,"resolveDictionary").mockResolvedValueOnce({...infinitiveResult(),status:"unavailable",matches:[]})
    .mockResolvedValue(infinitiveResult());
  render(<ThemeProvider><App user={user} client={client} onSignOut={()=>{}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");fireEvent.change(screen.getByLabelText("Text"),{target:{value:"erreichst"}});
  fireEvent.click(screen.getByRole("button",{name:"Search"}));
  expect(await screen.findByRole("alert")).toHaveProperty("textContent","Search is temporarily unavailable.");
  expect(screen.queryByText("Dictionary lookup completed")).toBeNull();expect(screen.queryByText("No matching meanings found.")).toBeNull();
  fireEvent.click(screen.getByRole("button",{name:"Search"}));expect(await screen.findByRole("heading",{name:"erreichen"})).toBeTruthy();
});

it("keeps the explicit selected-sense details API available for the replacement UI",async()=>{
  const client=fixtureClient();const core=infinitiveResult();
  const fetch=vi.spyOn(client,"requestDictionaryDetails").mockImplementation(async body=>({status:"ready",...body,requestId:null,reasonCode:null,
    match:{...structuredClone(core.matches[0]),lexeme:{...structuredClone(core.matches[0].lexeme),
      senses:[{...structuredClone(core.matches[0].lexeme.senses[0]),usageNote:"Use this meaning for reaching a goal.",
        referenceDefinition:{languageCode:"en",text:"to arrive at a goal"},referenceDefinitionStatus:"ready"}]}}}));
  const hook=renderHook(()=>{const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(core);
    return {...useDictionaryDetails(client,epoch,setValue),value};});
  expect(fetch).not.toHaveBeenCalled();
  const selected:DictionaryDetailsRequest={wordLexemeId:"lexeme-erreichen",wordSenseId:"sense-erreichen",
    referenceLanguage:"en",component:"sense_details",selector:null};
  await act(async()=>{await hook.result.current.loadDetails(selected);});
  expect(hook.result.current.value!.matches[0].lexeme.senses[0].usageNote).toBe("Use this meaning for reaching a goal.");
  expect(fetch).toHaveBeenCalledTimes(1);expect(fetch.mock.calls[0][0]).toEqual(selected);
});

it("keeps usable results and loaded details when another core request fails",async()=>{
  const client=fixtureClient();const core=structuredClone(result);core.corePage={operationId:"root",membershipRevision:1,nextPageNumber:3,
    hasMore:true,coverageStatus:"partial",reasonCode:null};
  client.continueDictionaryCore=async()=>({...core,status:"unavailable",matches:[],corePage:{...core.corePage!,hasMore:false,reasonCode:"no_supported_result"}});
  const hook=renderHook(()=>{const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(core);
    return {...useDictionaryDetails(client,epoch,setValue),value};});
  await act(async()=>{await hook.result.current.loadDetails(request);});
  await act(async()=>{await hook.result.current.loadMore(hook.result.current.value!);});
  expect(hook.result.current.moreStatus).toBe("unavailable");expect(hook.result.current.value?.matches).toHaveLength(1);
  expect(hook.result.current.value?.matches[0].lexeme.lexicalRelations?.some(r=>r.targetText==="laufen")).toBe(true);
});

it("preserves details received while a core continuation is in flight",async()=>{
  const client=fixtureClient();const core=structuredClone(result);core.matches[0].lexeme.senses[0].translations[0].usageNote=null;
  core.corePage={operationId:"root",membershipRevision:1,nextPageNumber:3,hasMore:true,coverageStatus:"partial",reasonCode:null};
  let release!: (value:DictionaryResolutionResultDto)=>void;client.continueDictionaryCore=()=>new Promise(done=>{release=done;});
  const hook=renderHook(()=>{const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(core);
    return {...useDictionaryDetails(client,epoch,setValue),value};});let pending!:Promise<void>;
  act(()=>{pending=hook.result.current.loadMore(core);});
  await act(async()=>{await hook.result.current.loadDetails(request);});
  const next=structuredClone(core);next.corePage!.hasMore=false;
  await act(async()=>{release(next);await pending;});
  expect(hook.result.current.value?.matches[0].lexeme.senses[0].translations[0].usageNote).toBe("movement");
});

it("retains earlier owners when a partial page supplies only a new owner",async()=>{
  const client=fixtureClient();const core=structuredClone(result);core.corePage={operationId:"root",membershipRevision:1,nextPageNumber:3,
    hasMore:true,coverageStatus:"partial",reasonCode:null};
  const next=structuredClone(core);next.corePage!.hasMore=false;next.matches[0].lexeme.id="lexeme-b";next.matches[0].lexeme.senses[0].id="sense-b";
  client.continueDictionaryCore=async()=>next;
  const hook=renderHook(()=>{const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(core);
    return {...useDictionaryDetails(client,epoch,setValue),value};});
  await act(async()=>{await hook.result.current.loadMore(core);});
  expect(hook.result.current.value?.matches.map(m=>m.lexeme.id)).toEqual(["lexeme-a","lexeme-b"]);
});

it("rejects continuation metadata belonging to another operation",async()=>{
  const client=fixtureClient();const core=structuredClone(result);core.corePage={operationId:"root",membershipRevision:1,nextPageNumber:3,
    hasMore:true,coverageStatus:"partial",reasonCode:null};
  const wrong=structuredClone(core);wrong.corePage!.operationId="other-root";client.continueDictionaryCore=async()=>wrong;
  const hook=renderHook(()=>{const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(core);
    return {...useDictionaryDetails(client,epoch,setValue),value};});
  await act(async()=>{await hook.result.current.loadMore(core);});
  expect(hook.result.current.moreStatus).toBe("unavailable");expect(hook.result.current.value?.corePage?.operationId).toBe("root");
});

it("keeps results visible when an explicit progress check is still pending at its polling bound",async()=>{
  vi.useFakeTimers();
  try {
    const client=fixtureClient();const core=structuredClone(result);core.corePage={operationId:"root",membershipRevision:1,nextPageNumber:3,
      hasMore:false,coverageStatus:"pending",reasonCode:null};
    client.readDictionaryCore=async()=>({...structuredClone(core),status:"unavailable",matches:[]});
    const hook=renderHook(()=>{const epoch=useRef(0);const [value,setValue]=useState<DictionaryResolutionResultDto|null>(core);
      return {...useDictionaryDetails(client,epoch,setValue),value};});let pending!:Promise<void>;
    await act(async()=>{pending=hook.result.current.loadMore(core);await Promise.resolve();});
    await act(async()=>{await vi.advanceTimersByTimeAsync(66_000);await pending;});
    expect(hook.result.current.moreStatus).toBe("pending");expect(hook.result.current.value?.matches).toHaveLength(1);
    expect(hook.result.current.value?.status).toBe("resolved");
  }finally{vi.useRealTimers();}
});
