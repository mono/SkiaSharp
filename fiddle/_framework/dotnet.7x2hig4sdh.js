//! Licensed to the .NET Foundation under one or more agreements.
//! The .NET Foundation licenses this file to you under the MIT license.

const e=()=>(async()=>{try{return new WebAssembly.Module(Uint8Array.from(atob("AGFzbQEAAAABBAFgAAADAgEAChABDgACaR9AAQMAAAsACxoL"),e=>e.codePointAt(0))),!0}catch(e){return!1}})(),o=async()=>WebAssembly.validate(new Uint8Array([0,97,115,109,1,0,0,0,1,5,1,96,0,1,123,3,2,1,0,10,15,1,13,0,65,1,253,15,65,2,253,15,253,128,2,11])),t=async()=>WebAssembly.validate(new Uint8Array([0,97,115,109,1,0,0,0,1,5,1,96,0,1,123,3,2,1,0,10,10,1,8,0,65,0,253,15,253,98,11])),n=Symbol.for("wasm promise_control");function r(e,o){let t=null;const r=new Promise(function(n,r){t={isDone:!1,promise:null,resolve:o=>{t.isDone||(t.isDone=!0,n(o),e&&e())},reject:e=>{t.isDone||(t.isDone=!0,r(e),o&&o())}}});t.promise=r;const s=r;return s[n]=t,{promise:s,promise_control:t}}function s(e){return e[n]}function i(e){e&&function(e){return void 0!==e[n]}(e)||We(!1,"Promise is not controllable")}const a="__mono_message__",l=["debug","log","trace","warn","info","error"],c="MONO_WASM: ";let d,u,f,m,g,p;function h(e){m=e}function b(e){if(ke.diagnosticTracing){const o="function"==typeof e?e():e;console.debug(c+o)}}function w(e,...o){console.info(c+e,...o)}function y(e,...o){console.info(e,...o)}function v(e,...o){console.warn(c+e,...o)}function _(e,...o){if(o&&o.length>0&&o[0]&&"object"==typeof o[0]){if(o[0].silent)return;if(o[0].toString)return void console.error(c+e,o[0].toString())}console.error(c+e,...o)}function A(e,o,t){return function(...n){try{let r=n[0];if(void 0===r)r="undefined";else if(null===r)r="null";else if("function"==typeof r)r=r.toString();else if("string"!=typeof r)try{r=JSON.stringify(r)}catch(e){r=r.toString()}o(t?JSON.stringify({method:e,payload:r,arguments:n.slice(1)}):[e+r,...n.slice(1)])}catch(e){f.error(`proxyConsole failed: ${e}`)}}}function x(e,o,t){u=o,m=e,f={...o};const n=`${t}/console`.replace("https://","wss://").replace("http://","ws://");d=new WebSocket(n),d.addEventListener("error",R),d.addEventListener("close",j),function(){for(const e of l)u[e]=A(`console.${e}`,E,!0)}()}function T(e){let o=30;const t=()=>{d?0==d.bufferedAmount||0==o?(e&&y(e),function(){for(const e of l)u[e]=A(`console.${e}`,f.log,!1)}(),d.removeEventListener("error",R),d.removeEventListener("close",j),d.close(1e3,e),d=void 0):(o--,globalThis.setTimeout(t,100)):e&&f&&f.log(e)};t()}function E(e){d&&d.readyState===WebSocket.OPEN?d.send(e):f.log(e)}function R(e){f.error(`[${m}] proxy console websocket error: ${e}`,e)}function j(e){f.debug(`[${m}] proxy console websocket closed: ${e}`,e)}function D(){ke.preferredIcuAsset=C(ke.config);let e="invariant"==ke.config.globalizationMode;if(!e)if(ke.preferredIcuAsset)ke.diagnosticTracing&&b("ICU data archive(s) available, disabling invariant mode");else{if("custom"===ke.config.globalizationMode||"all"===ke.config.globalizationMode||"sharded"===ke.config.globalizationMode){const e="invariant globalization mode is inactive and no ICU data archives are available";throw _(`ERROR: ${e}`),new Error(e)}ke.diagnosticTracing&&b("ICU data archive(s) not available, using invariant globalization mode"),e=!0,ke.preferredIcuAsset=null}const o="DOTNET_SYSTEM_GLOBALIZATION_INVARIANT",t=ke.config.environmentVariables;if(void 0===t[o]&&e&&(t[o]="1"),void 0===t.TZ)try{const e=Intl.DateTimeFormat().resolvedOptions().timeZone||null;e&&(t.TZ=e)}catch(e){w("failed to detect timezone, will fallback to UTC")}}function C(e){var o;if((null===(o=e.resources)||void 0===o?void 0:o.icu)&&"invariant"!=e.globalizationMode){const o=e.applicationCulture||(Me?globalThis.navigator&&globalThis.navigator.languages&&globalThis.navigator.languages[0]:Intl.DateTimeFormat().resolvedOptions().locale);e.applicationCulture||(e.applicationCulture=o);const t=e.resources.icu;let n=null;if("custom"===e.globalizationMode){if(t.length>=1)return t[0].name}else o&&"all"!==e.globalizationMode?"sharded"===e.globalizationMode&&(n=function(e){const o=e.split("-")[0];return"en"===o||["fr","fr-FR","it","it-IT","de","de-DE","es","es-ES"].includes(e)?"icudt_EFIGS.dat":["zh","ko","ja"].includes(o)?"icudt_CJK.dat":"icudt_no_CJK.dat"}(o)):n="icudt.dat";if(n)for(let e=0;e<t.length;e++){const o=t[e];if(o.virtualPath===n)return o.name}}return e.globalizationMode="invariant",null}(new Date).valueOf();const M=class{constructor(e){this.url=e}toString(){return this.url}};async function S(e){if(Se&&"function"!=typeof globalThis.atob){const e="ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";globalThis.atob=o=>{const t=String(o).replace(/=+$/,"");let n="";for(let o=0,r=0,s=0;s<t.length;s++){const i=e.indexOf(t.charAt(s));-1!==i&&(r=o%4?64*r+i:i,o++%4&&(n+=String.fromCharCode(255&r>>(-2*o&6))))}return n}}if(Re){const e=await import(/*! webpackIgnore: true */"process"),o=14;if(e.versions.node.split(".")[0]<o)throw new Error(`NodeJS at '${e.execPath}' has too low version '${e.versions.node}', please use at least ${o}.`)}const o=/*! webpackIgnore: true */import.meta.url,t=o.indexOf("?");var n;if(t>0&&(ke.modulesUniqueQuery=o.substring(t)),ke.scriptUrl=o.replace(/\\/g,"/").replace(/[?#].*/,""),ke.scriptDirectory=(n=ke.scriptUrl).slice(0,n.lastIndexOf("/"))+"/",ke.locateFile=e=>"URL"in globalThis&&globalThis.URL!==M?new URL(e,ke.scriptDirectory).toString():I(e)?e:ke.scriptDirectory+e,ke.fetch_like=U,ke.out=console.log,ke.err=console.error,ke.onDownloadResourceProgress=e.onDownloadResourceProgress,Me&&globalThis.navigator){const e=globalThis.navigator,o=e.userAgentData&&e.userAgentData.brands;o&&o.length>0?ke.isChromium=o.some(e=>"Google Chrome"===e.brand||"Microsoft Edge"===e.brand||"Chromium"===e.brand):e.userAgent&&(ke.isChromium=e.userAgent.includes("Chrome"),ke.isFirefox=e.userAgent.includes("Firefox"))}void 0===globalThis.URL&&(globalThis.URL=M)}async function U(e,o){try{const t="function"==typeof globalThis.fetch;if(Re){const n=e.startsWith("file://");if(!n&&t)return globalThis.fetch(e,o||{credentials:"same-origin"});g||(p=await import(/*! webpackIgnore: true */"url"),g=await import(/*! webpackIgnore: true */"fs")),n&&(e=p.fileURLToPath(e));const r=await g.promises.readFile(e);return{ok:!0,headers:{length:0,get:()=>null},url:e,arrayBuffer:()=>r,json:()=>JSON.parse(r),text:()=>{throw new Error("NotImplementedException")}}}if(t)return globalThis.fetch(e,o||{credentials:"same-origin"});if("function"==typeof read)return{ok:!0,url:e,headers:{length:0,get:()=>null},arrayBuffer:()=>new Uint8Array(read(e,"binary")),json:()=>JSON.parse(read(e,"utf8")),text:()=>read(e,"utf8")}}catch(o){return{ok:!1,url:e,status:500,headers:{length:0,get:()=>null},statusText:"ERR28: "+o,arrayBuffer:()=>{throw o},json:()=>{throw o},text:()=>{throw o}}}throw new Error("No fetch implementation available")}const P=/^[a-zA-Z][a-zA-Z\d+\-.]*?:\/\//,k=/[a-zA-Z]:[\\/]/;function I(e){return Re||Se?e.startsWith("/")||e.startsWith("\\")||-1!==e.indexOf("///")||k.test(e):P.test(e)}let O,$=0;const L=[],N=[],z=new Map,F={"js-module-runtime":!0,"js-module-dotnet":!0,"js-module-native":!0,"js-module-diagnostics":!0},W={...F,"js-module-library-initializer":!0},V={...F,dotnetwasm:!0,heap:!0,manifest:!0},B={...W,manifest:!0},J={...W,dotnetwasm:!0},H={dotnetwasm:!0,symbols:!0},Q={...W,dotnetwasm:!0,symbols:!0},q={symbols:!0};function G(e){return!("icu"==e.behavior&&e.name!=ke.preferredIcuAsset)}function Z(e,o,t){null!=o||(o=[]),We(1==o.length,`Expect to have one ${t} asset in resources`);const n=o[0];return n.behavior=t,K(n),e.push(n),n}function K(e){V[e.behavior]&&z.set(e.behavior,e)}function X(e){We(V[e],`Unknown single asset behavior ${e}`);const o=z.get(e);if(o&&!o.resolvedUrl)if(o.resolvedUrl=ke.locateFile(o.name),F[o.behavior]){const e=me(o);e?("string"!=typeof e&&We(!1,"loadBootResource response for 'dotnetjs' type should be a URL string"),o.resolvedUrl=e):o.resolvedUrl=le(o.resolvedUrl,o.behavior)}else if("dotnetwasm"!==o.behavior)throw new Error(`Unknown single asset behavior ${e}`);return o}function Y(e){const o=X(e);return We(o,`Single asset for ${e} not found`),o}let ee=!1;async function oe(){if(!ee){ee=!0,ke.diagnosticTracing&&b("mono_download_assets");try{const e=[],o=[],t=(e,o)=>{!Q[e.behavior]&&G(e)&&ke.expected_instantiated_assets_count++,!J[e.behavior]&&G(e)&&(ke.expected_downloaded_assets_count++,o.push(se(e)))};for(const o of L)t(o,e);for(const e of N)t(e,o);ke.allDownloadsQueued.promise_control.resolve(),Promise.all([...e,...o]).then(()=>{ke.allDownloadsFinished.promise_control.resolve()}).catch(e=>{throw ke.err("Error in mono_download_assets: "+e),Xe(1,e),e}),await ke.runtimeModuleLoaded.promise;const n=async e=>{const o=await e;if(H[o.behavior])return"symbols"===o.behavior&&(await Pe.instantiate_symbols_asset(o),ge(o)),void++ke.actual_downloaded_assets_count;if(o.buffer){if(!Q[o.behavior]){o.buffer&&"object"==typeof o.buffer||We(!1,"asset buffer must be array-like or buffer-like or promise of these"),"string"!=typeof o.resolvedUrl&&We(!1,"resolvedUrl must be string");const e=o.resolvedUrl,t=await o.buffer,n=new Uint8Array(t);ge(o),await Pe.beforeOnRuntimeInitialized.promise,await Pe.afterInstantiateWasm.promise,Pe.instantiate_asset(o,e,n)}}else o.isOptional||We(!1,"Expected asset to have the downloaded buffer"),!J[o.behavior]&&G(o)&&ke.expected_downloaded_assets_count--,!Q[o.behavior]&&G(o)&&ke.expected_instantiated_assets_count--},r=[],s=[];for(const o of e)r.push(n(o));for(const e of o)s.push(n(e));Promise.all(r).then(()=>{Ce||Pe.coreAssetsInMemory.promise_control.resolve()}).catch(e=>{throw ke.err("Error in mono_download_assets: "+e),Xe(1,e),e}),Promise.all(s).then(async()=>{Ce||(await Pe.coreAssetsInMemory.promise,Pe.allAssetsInMemory.promise_control.resolve())}).catch(e=>{throw ke.err("Error in mono_download_assets: "+e),Xe(1,e),e})}catch(e){throw ke.err("Error in mono_download_assets: "+e),e}}}let te=!1;function ne(){if(te)return;te=!0;const e=ke.config,o=[];if(e.assets)for(const o of e.assets)"object"!=typeof o&&We(!1,`asset must be object, it was ${typeof o} : ${o}`),"string"!=typeof o.behavior&&We(!1,"asset behavior must be known string"),"string"!=typeof o.name&&We(!1,"asset name must be string"),o.resolvedUrl&&"string"!=typeof o.resolvedUrl&&We(!1,"asset resolvedUrl could be string"),o.hash&&"string"!=typeof o.hash&&We(!1,"asset resolvedUrl could be string"),o.pendingDownload&&"object"!=typeof o.pendingDownload&&We(!1,"asset pendingDownload could be object"),o.isCore?L.push(o):N.push(o),K(o);else if(e.resources){const t=e.resources;t.wasmNative||We(!1,"resources.wasmNative must be defined"),t.jsModuleNative||We(!1,"resources.jsModuleNative must be defined"),t.jsModuleRuntime||We(!1,"resources.jsModuleRuntime must be defined"),Z(N,t.wasmNative,"dotnetwasm"),Z(o,t.jsModuleNative,"js-module-native"),Z(o,t.jsModuleRuntime,"js-module-runtime"),t.jsModuleDiagnostics&&Z(o,t.jsModuleDiagnostics,"js-module-diagnostics");const n=(e,o,t)=>{const n=e;n.behavior=o,t?(n.isCore=!0,L.push(n)):N.push(n)};if(t.coreAssembly)for(let e=0;e<t.coreAssembly.length;e++)n(t.coreAssembly[e],"assembly",!0);if(t.assembly)for(let e=0;e<t.assembly.length;e++)n(t.assembly[e],"assembly",!t.coreAssembly);if(0!=e.debugLevel&&ke.isDebuggingSupported()){if(t.corePdb)for(let e=0;e<t.corePdb.length;e++)n(t.corePdb[e],"pdb",!0);if(t.pdb)for(let e=0;e<t.pdb.length;e++)n(t.pdb[e],"pdb",!t.corePdb)}if(e.loadAllSatelliteResources&&t.satelliteResources)for(const e in t.satelliteResources)for(let o=0;o<t.satelliteResources[e].length;o++){const r=t.satelliteResources[e][o];r.culture=e,n(r,"resource",!t.coreAssembly)}if(t.coreVfs)for(let e=0;e<t.coreVfs.length;e++)n(t.coreVfs[e],"vfs",!0);if(t.vfs)for(let e=0;e<t.vfs.length;e++)n(t.vfs[e],"vfs",!t.coreVfs);const r=C(e);if(r&&t.icu)for(let e=0;e<t.icu.length;e++){const o=t.icu[e];o.name===r&&n(o,"icu",!1)}if(t.wasmSymbols)for(let e=0;e<t.wasmSymbols.length;e++)n(t.wasmSymbols[e],"symbols",!1)}if(e.appsettings)for(let o=0;o<e.appsettings.length;o++){const t=e.appsettings[o],n=pe(t);"appsettings.json"!==n&&n!==`appsettings.${e.applicationEnvironment}.json`||N.push({name:t,behavior:"vfs",cache:"no-cache",useCredentials:!0})}e.assets=[...L,...N,...o]}async function re(e){const o=await se(e);return await o.pendingDownloadInternal.response,o.buffer}async function se(e){try{return await ie(e)}catch(o){if(!ke.enableDownloadRetry)throw o;if(Se||Re)throw o;if(e.pendingDownload&&e.pendingDownloadInternal==e.pendingDownload)throw o;if(e.resolvedUrl&&-1!=e.resolvedUrl.indexOf("file://"))throw o;const t="force-cache"===e.cache;if(o&&404==o.status&&!t)throw o;t&&(e.cache="reload"),e.pendingDownloadInternal=void 0,await ke.allDownloadsQueued.promise;try{return ke.diagnosticTracing&&b(`Retrying download '${e.name}'`),await ie(e)}catch(o){if(t&&o instanceof Error&&"status"in o&&404===o.status)throw o;return e.pendingDownloadInternal=void 0,await new Promise(e=>globalThis.setTimeout(e,100)),ke.diagnosticTracing&&b(`Retrying download (2) '${e.name}' after delay`),await ie(e)}}}async function ie(e){for(;O;)await O.promise;try{++$,$==ke.maxParallelDownloads&&(ke.diagnosticTracing&&b("Throttling further parallel downloads"),O=r());const o=await async function(e){if(e.pendingDownload&&(e.pendingDownloadInternal=e.pendingDownload),e.pendingDownloadInternal&&e.pendingDownloadInternal.response)return e.pendingDownloadInternal.response;if(e.buffer){const o=await e.buffer;return e.resolvedUrl||(e.resolvedUrl="undefined://"+e.name),e.pendingDownloadInternal={url:e.resolvedUrl,name:e.name,response:Promise.resolve({ok:!0,arrayBuffer:()=>o,json:()=>JSON.parse(new TextDecoder("utf-8").decode(o)),text:()=>new TextDecoder("utf-8").decode(o),headers:{get:()=>{}}})},e.pendingDownloadInternal.response}const o=e.loadRemote&&ke.config.remoteSources?ke.config.remoteSources:[""];let t;for(let n of o){n=n.trim(),"./"===n&&(n="");const o=ae(e,n);e.name===o?ke.diagnosticTracing&&b(`Attempting to download '${o}'`):ke.diagnosticTracing&&b(`Attempting to download '${o}' for ${e.name}`);try{e.resolvedUrl=o;const n=ue(e);if(e.pendingDownloadInternal=n,t=await n.response,!t||!t.ok)continue;return t}catch(e){t||(t={ok:!1,url:o,status:0,statusText:""+e});continue}}const n=e.isOptional||e.name.match(/\.pdb$/)&&ke.config.ignorePdbLoadErrors;if(t||We(!1,`Response undefined ${e.name}`),!n){const o=new Error(`download '${t.url}' for ${e.name} failed ${t.status} ${t.statusText}`);throw o.status=t.status,o}w(`optional download '${t.url}' for ${e.name} failed ${t.status} ${t.statusText}`)}(e);if(!o)return e;const t=("force-cache"===e.cache||"reload"===e.cache)&&"vfs"!==e.behavior&&"symbols"!==e.behavior;if(t&&"0"===o.headers.get("Content-Length"))throw new Error(`Failed to load resource '${e.name}': empty response`);if(H[e.behavior])return e;const n=await o.arrayBuffer();if(t&&0===n.byteLength)throw new Error(`Failed to load resource '${e.name}': empty response`);return e.buffer=n,++ke.actual_downloaded_assets_count,e}finally{if(--$,O&&$==ke.maxParallelDownloads-1){ke.diagnosticTracing&&b("Resuming more parallel downloads");const e=O;O=void 0,e.promise_control.resolve()}}}function ae(e,o){let t;return null==o&&We(!1,`sourcePrefix must be provided for ${e.name}`),e.resolvedUrl?t=e.resolvedUrl:(t=""===o?"assembly"===e.behavior||"pdb"===e.behavior?e.name:"resource"===e.behavior&&e.culture&&""!==e.culture?`${e.culture}/${e.name}`:e.name:o+e.name,t=le(ke.locateFile(t),e.behavior)),t&&"string"==typeof t||We(!1,"attemptUrl need to be path or url string"),t}function le(e,o){return ke.modulesUniqueQuery&&B[o]&&(e+=ke.modulesUniqueQuery),e}const ce=new Set,de=new Set;function ue(e){try{e.resolvedUrl||We(!1,"Request's resolvedUrl must be set");const o=function(e){let o=e.resolvedUrl;if(ke.loadBootResource){const t=me(e);if(t instanceof Promise)return t;"string"==typeof t&&(o=t)}const t={};return e.cache?t.cache=e.cache:ke.config.disableNoCacheFetch||(t.cache="no-cache"),e.useCredentials?t.credentials="include":!ke.config.disableIntegrityCheck&&e.hash&&(t.integrity=e.hash),ke.fetch_like(o,t)}(e),t={name:e.name,url:e.resolvedUrl,response:o};return de.add(e.name),t.response=t.response.then(o=>{var t;return ce.has(e.name)||("assembly"==e.behavior&&ke.loadedAssemblies.push(e.name),null===(t=ke.onDownloadResourceProgress)||void 0===t||t.call(ke,ce.size+1,de.size),ce.add(e.name)),o}),t}catch(o){const t={ok:!1,url:e.resolvedUrl,status:500,statusText:"ERR29: "+o,arrayBuffer:()=>{throw o},json:()=>{throw o}};return{name:e.name,url:e.resolvedUrl,response:Promise.resolve(t)}}}const fe={resource:"assembly",assembly:"assembly",pdb:"pdb",icu:"globalization",vfs:"configuration",manifest:"manifest",dotnetwasm:"dotnetwasm","js-module-dotnet":"dotnetjs","js-module-native":"dotnetjs","js-module-runtime":"dotnetjs"};function me(e){var o;if(ke.loadBootResource){const t=null!==(o=e.hash)&&void 0!==o?o:"",n=e.resolvedUrl,r=fe[e.behavior];if(r){const o=ke.loadBootResource(r,e.name,n,t,e.behavior);return"string"==typeof o?function(e){return"string"!=typeof e&&We(!1,"url must be a string"),!I(e)&&0!==e.indexOf("./")&&0!==e.indexOf("../")&&globalThis.URL&&globalThis.document&&globalThis.document.baseURI&&(e=new URL(e,globalThis.document.baseURI).toString()),e}(o):o}}}function ge(e){e.pendingDownloadInternal=null,e.pendingDownload=null,e.buffer=null,e.moduleExports=null}function pe(e){let o=e.lastIndexOf("/");return o>=0&&o++,e.substring(o)}async function he(e){e&&await Promise.all((null!=e?e:[]).map(e=>async function(e){try{const o=e.name;if(!e.moduleExports){const t=le(ke.locateFile(o),"js-module-library-initializer");ke.diagnosticTracing&&b(`Attempting to import '${t}' for ${e}`),e.moduleExports=await import(/*! webpackIgnore: true */t)}ke.libraryInitializers.push({scriptName:o,exports:e.moduleExports})}catch(o){v(`Failed to import library initializer '${e}': ${o}`)}}(e)))}async function be(e,o){if(!ke.libraryInitializers)return;const t=[];for(let n=0;n<ke.libraryInitializers.length;n++){const r=ke.libraryInitializers[n];r.exports[e]&&t.push(we(r.scriptName,e,()=>r.exports[e](...o)))}await Promise.all(t)}async function we(e,o,t){try{await t()}catch(t){throw v(`Failed to invoke '${o}' on library initializer '${e}': ${t}`),Xe(1,t),t}}function ye(e,o){if(e===o)return e;const t={...o};return void 0!==t.assets&&t.assets!==e.assets&&(t.assets=[...e.assets||[],...t.assets||[]]),void 0!==t.resources&&(t.resources=_e(e.resources||{assembly:[],jsModuleNative:[],jsModuleRuntime:[],wasmNative:[]},t.resources)),void 0!==t.environmentVariables&&(t.environmentVariables={...e.environmentVariables||{},...t.environmentVariables||{}}),void 0!==t.runtimeOptions&&t.runtimeOptions!==e.runtimeOptions&&(t.runtimeOptions=[...e.runtimeOptions||[],...t.runtimeOptions||[]]),Object.assign(e,t)}function ve(e,o){if(e===o)return e;const t={...o};return t.config&&(e.config||(e.config={}),t.config=ye(e.config,t.config)),Object.assign(e,t)}function _e(e,o){if(e===o)return e;const t={...o};return void 0!==t.coreAssembly&&(t.coreAssembly=[...e.coreAssembly||[],...t.coreAssembly||[]]),void 0!==t.assembly&&(t.assembly=[...e.assembly||[],...t.assembly||[]]),void 0!==t.lazyAssembly&&(t.lazyAssembly=[...e.lazyAssembly||[],...t.lazyAssembly||[]]),void 0!==t.corePdb&&(t.corePdb=[...e.corePdb||[],...t.corePdb||[]]),void 0!==t.pdb&&(t.pdb=[...e.pdb||[],...t.pdb||[]]),void 0!==t.jsModuleNative&&(t.jsModuleNative=[...e.jsModuleNative||[],...t.jsModuleNative||[]]),void 0!==t.jsModuleDiagnostics&&(t.jsModuleDiagnostics=[...e.jsModuleDiagnostics||[],...t.jsModuleDiagnostics||[]]),void 0!==t.jsModuleRuntime&&(t.jsModuleRuntime=[...e.jsModuleRuntime||[],...t.jsModuleRuntime||[]]),void 0!==t.wasmSymbols&&(t.wasmSymbols=[...e.wasmSymbols||[],...t.wasmSymbols||[]]),void 0!==t.wasmNative&&(t.wasmNative=[...e.wasmNative||[],...t.wasmNative||[]]),void 0!==t.icu&&(t.icu=[...e.icu||[],...t.icu||[]]),void 0!==t.satelliteResources&&(t.satelliteResources=function(e,o){if(e===o)return e;for(const t in o)e[t]=[...e[t]||[],...o[t]||[]];return e}(e.satelliteResources||{},t.satelliteResources||{})),void 0!==t.modulesAfterConfigLoaded&&(t.modulesAfterConfigLoaded=[...e.modulesAfterConfigLoaded||[],...t.modulesAfterConfigLoaded||[]]),void 0!==t.modulesAfterRuntimeReady&&(t.modulesAfterRuntimeReady=[...e.modulesAfterRuntimeReady||[],...t.modulesAfterRuntimeReady||[]]),void 0!==t.extensions&&(t.extensions={...e.extensions||{},...t.extensions||{}}),void 0!==t.vfs&&(t.vfs=[...e.vfs||[],...t.vfs||[]]),Object.assign(e,t)}function Ae(){const e=ke.config;if(e.environmentVariables=e.environmentVariables||{},e.runtimeOptions=e.runtimeOptions||[],e.resources=e.resources||{assembly:[],jsModuleNative:[],jsModuleRuntime:[],wasmNative:[],vfs:[],satelliteResources:{}},e.assets){ke.diagnosticTracing&&b("config.assets is deprecated, use config.resources instead");for(const o of e.assets){const t={};switch(o.behavior){case"assembly":t.assembly=[o];break;case"pdb":t.pdb=[o];break;case"resource":t.satelliteResources={},t.satelliteResources[o.culture]=[o];break;case"icu":t.icu=[o];break;case"symbols":t.wasmSymbols=[o];break;case"vfs":t.vfs=[o];break;case"dotnetwasm":t.wasmNative=[o];break;case"js-module-runtime":t.jsModuleRuntime=[o];break;case"js-module-native":t.jsModuleNative=[o];break;case"js-module-diagnostics":t.jsModuleDiagnostics=[o];break;case"js-module-dotnet":break;default:throw new Error(`Unexpected behavior ${o.behavior} of asset ${o.name}`)}_e(e.resources,t)}}e.debugLevel,void 0===e.virtualWorkingDirectory&&(e.virtualWorkingDirectory=Ue),e.applicationEnvironment||(e.applicationEnvironment="Production"),e.applicationCulture&&(e.environmentVariables.LANG=`${e.applicationCulture}.UTF-8`),Pe.diagnosticTracing=ke.diagnosticTracing=!!e.diagnosticTracing,Pe.waitForDebugger=e.waitForDebugger,ke.maxParallelDownloads=e.maxParallelDownloads||ke.maxParallelDownloads,ke.enableDownloadRetry=void 0!==e.enableDownloadRetry?e.enableDownloadRetry:ke.enableDownloadRetry}let xe=!1;async function Te(e){var o;if(xe)await ke.afterConfigLoaded.promise;else try{if(xe=!0,Ae(),await he(null===(o=ke.config.resources)||void 0===o?void 0:o.modulesAfterConfigLoaded),await be("onRuntimeConfigLoaded",[ke.config]),e.onConfigLoaded)try{await e.onConfigLoaded(ke.config,Oe),Ae()}catch(e){throw _("onConfigLoaded() failed",e),e}Ae(),ke.afterConfigLoaded.promise_control.resolve(ke.config)}catch(o){const t=`Failed to initialize config ${o} ${null==o?void 0:o.stack}`;throw ke.config=e.config=Object.assign(ke.config,{message:t,error:o,isError:!0}),Xe(1,new Error(t)),o}}function Ee(){return!!globalThis.navigator&&(ke.isChromium||ke.isFirefox)}"function"==typeof importScripts&&(globalThis.dotnetSidecar=!0);const Re="object"==typeof process&&"object"==typeof process.versions&&"string"==typeof process.versions.node,je="function"==typeof importScripts,De=je&&"undefined"!=typeof dotnetSidecar,Ce=je&&!De,Me="object"==typeof window||je&&!Re,Se=!Me&&!Re,Ue="/";let Pe={},ke={},Ie={},Oe={},$e={},Le=!1;const Ne={},ze={config:Ne},Fe={mono:{},binding:{},internal:$e,module:ze,loaderHelpers:ke,runtimeHelpers:Pe,diagnosticHelpers:Ie,api:Oe};function We(e,o){if(e)return;const t="Assert failed: "+("function"==typeof o?o():o),n=new Error(t);_(t,n),Pe.nativeAbort(n)}function Ve(){return void 0!==ke.exitCode}function Be(){return Pe.runtimeReady&&!Ve()}function Je(){Ve()&&We(!1,`.NET runtime already exited with ${ke.exitCode} ${ke.exitReason}. You can use dotnet.runMain() which doesn't exit the runtime.`),Pe.runtimeReady||We(!1,".NET runtime didn't start yet. Please call dotnet.create() first.")}function He(){Me&&(globalThis.addEventListener("unhandledrejection",eo),globalThis.addEventListener("error",oo))}let Qe,qe;function Ge(){Qe=ze.onAbort,qe=ze.onExit,ze.onAbort=Ke,ze.onExit=Ze}function Ze(e){qe&&qe(e),Xe(e,ke.exitReason)}function Ke(e){Qe&&Qe(e||ke.exitReason),Xe(1,e||ke.exitReason)}function Xe(e,o){var t;const n=o&&"object"==typeof o;e=n&&"number"==typeof o.status?o.status:void 0===e?-1:e;const r=n&&"string"==typeof o.message?o.message:""+o;(o=n?o:Pe.ExitStatus?function(e,o){const t=new Pe.ExitStatus(e);return t.message=o,t.toString=()=>o,t}(e,r):new Error("Exit with code "+e+" "+r)).status=e,o.message||(o.message=r);const s=""+(o.stack||(new Error).stack);try{Object.defineProperty(o,"stack",{get:()=>s})}catch(e){}const i=!!o.silent;if(o.silent=!0,Ve())ke.diagnosticTracing&&b("mono_exit called after exit");else{try{ze.onAbort==Ke&&(ze.onAbort=Qe),ze.onExit==Ze&&(ze.onExit=qe),Me&&(globalThis.removeEventListener("unhandledrejection",eo),globalThis.removeEventListener("error",oo)),Pe.runtimeReady?(Pe.jiterpreter_dump_stats&&Pe.jiterpreter_dump_stats(!1),0===e&&(null===(t=ke.config)||void 0===t?void 0:t.interopCleanupOnExit)&&Pe.forceDisposeProxies(!0,!0)):(ke.diagnosticTracing&&b(`abort_startup, reason: ${o}`),function(e){ke.allDownloadsQueued.promise_control.reject(e),ke.allDownloadsFinished.promise_control.reject(e),ke.afterConfigLoaded.promise_control.reject(e),ke.wasmCompilePromise.promise_control.reject(e),ke.runtimeModuleLoaded.promise_control.reject(e),Pe.dotnetReady&&(Pe.dotnetReady.promise_control.reject(e),Pe.afterInstantiateWasm.promise_control.reject(e),Pe.afterPreRun.promise_control.reject(e),Pe.beforeOnRuntimeInitialized.promise_control.reject(e),Pe.afterOnRuntimeInitialized.promise_control.reject(e),Pe.afterPostRun.promise_control.reject(e))}(o))}catch(e){v("mono_exit A failed",e)}try{i||(function(e,o){if(0!==e&&o){const e=Pe.ExitStatus&&o instanceof Pe.ExitStatus?b:_;"string"==typeof o?e(o):(void 0===o.stack&&(o.stack=(new Error).stack+""),o.message?e(Pe.stringify_as_error_with_stack?Pe.stringify_as_error_with_stack(o.message+"\n"+o.stack):o.message+"\n"+o.stack):e(JSON.stringify(o)))}!Ce&&ke.config&&(ke.config.logExitCode?ke.config.forwardConsole?T("WASM EXIT "+e):y("WASM EXIT "+e):ke.config.forwardConsole&&T())}(e,o),function(e){if(Me&&!Ce&&ke.config&&ke.config.appendElementOnExit&&document){const o=document.createElement("label");o.id="tests_done",0!==e&&(o.style.background="red"),o.innerHTML=""+e,document.body.appendChild(o)}}(e))}catch(e){v("mono_exit B failed",e)}ke.exitCode=e,ke.exitReason||(ke.exitReason=o),!Ce&&Pe.runtimeReady&&ze.runtimeKeepalivePop()}if(ke.config&&ke.config.asyncFlushOnExit&&0===e)throw(async()=>{try{await async function(){if(Re)try{const e=await import(/*! webpackIgnore: true */"process"),o=e=>new Promise((o,t)=>{e.on("error",t),e.end("","utf8",o)}),t=o(e.stderr),n=o(e.stdout);let r;const s=new Promise(e=>{r=setTimeout(()=>e("timeout"),1e3)});await Promise.race([Promise.all([n,t]),s]),clearTimeout(r)}catch(e){_(`flushing std* streams failed: ${e}`)}}()}finally{Ye(e,o)}})(),o;Ye(e,o)}function Ye(e,o){if(Pe.runtimeReady&&Pe.nativeExit)try{Pe.nativeExit(e)}catch(e){!Pe.ExitStatus||e instanceof Pe.ExitStatus||v("set_exit_code_and_quit_now failed: "+e.toString())}if(0!==e||!Me)throw Re?process.exit(e):Pe.quit&&Pe.quit(e,o),o}function eo(e){to(e,e.reason,"rejection")}function oo(e){to(e,e.error,"error")}function to(e,o,t){e.preventDefault();try{o||(o=new Error("Unhandled "+t)),void 0===o.stack&&(o.stack=(new Error).stack),o.stack=o.stack+"",o.silent||(_("Unhandled error:",o),Xe(1,o))}catch(e){}}!function(n){if(Le)throw new Error("Loader module already loaded");Le=!0,Pe=n.runtimeHelpers,ke=n.loaderHelpers,Ie=n.diagnosticHelpers,Oe=n.api,$e=n.internal,Object.assign(Oe,{INTERNAL:$e,invokeLibraryInitializers:be}),Object.assign(n.module,{config:ye(Ne,{environmentVariables:{}})});const a={mono_wasm_bindings_is_ready:!1,config:n.module.config,diagnosticTracing:!1,nativeAbort:e=>{throw e||new Error("abort")},nativeExit:e=>{throw new Error("exit:"+e)}},l={gitHash:"d203efbcc95e6e682202de9bfe890a1bfd20a3f9",config:n.module.config,diagnosticTracing:!1,maxParallelDownloads:16,enableDownloadRetry:!0,_loaded_files:[],loadedFiles:[],loadedAssemblies:[],libraryInitializers:[],workerNextNumber:1,actual_downloaded_assets_count:0,actual_instantiated_assets_count:0,expected_downloaded_assets_count:0,expected_instantiated_assets_count:0,afterConfigLoaded:r(),allDownloadsQueued:r(),allDownloadsFinished:r(),wasmCompilePromise:r(),runtimeModuleLoaded:r(),loadingWorkers:r(),is_exited:Ve,is_runtime_running:Be,assert_runtime_running:Je,mono_exit:Xe,createPromiseController:r,getPromiseController:s,assertIsControllablePromise:i,mono_download_assets:oe,resolve_single_asset_path:Y,setup_proxy_console:x,set_thread_prefix:h,installUnhandledErrorHandler:He,retrieve_asset_download:re,invokeLibraryInitializers:be,isDebuggingSupported:Ee,exceptionsFinal:e,simd:t,relaxedSimd:o};Object.assign(Pe,a),Object.assign(ke,l)}(Fe);let no,ro,so,io=!1,ao=!1;async function lo(e){if(!ao){if(ao=!0,Me&&ke.config.forwardConsole&&void 0!==globalThis.WebSocket&&x("main",globalThis.console,globalThis.location.origin),ze||We(!1,"Null moduleConfig"),ke.config||We(!1,"Null moduleConfig.config"),"function"==typeof e){const o=e(Fe.api);if(o.ready)throw new Error("Module.ready couldn't be redefined.");Object.assign(ze,o),ve(ze,o)}else{if("object"!=typeof e)throw new Error("Can't use moduleFactory callback of createDotnetRuntime function.");ve(ze,e)}await S(ze)}}async function co(e){return await lo(e),ke.config.exitOnUnhandledError&&He(),Ge(),async function(){var e;await Te(ze),ne();const o=uo();(async function(){try{const e=Y("dotnetwasm");await se(e),e&&e.pendingDownloadInternal&&e.pendingDownloadInternal.response||We(!1,"Can't load dotnet.native.wasm");const o=await e.pendingDownloadInternal.response,t=o.headers&&o.headers.get?o.headers.get("Content-Type"):void 0;let n;if("function"==typeof WebAssembly.compileStreaming&&"application/wasm"===t)n=await WebAssembly.compileStreaming(o);else{Me&&"application/wasm"!==t&&v('WebAssembly resource does not have the expected content type "application/wasm", so falling back to slower ArrayBuffer instantiation.');const e=await o.arrayBuffer();ke.diagnosticTracing&&b("instantiate_wasm_module buffered"),n=Se?await Promise.resolve(new WebAssembly.Module(e)):await WebAssembly.compile(e)}e.pendingDownloadInternal=null,e.pendingDownload=null,e.buffer=null,e.moduleExports=null,ke.wasmCompilePromise.promise_control.resolve(n)}catch(e){ke.wasmCompilePromise.promise_control.reject(e)}})(),setTimeout(async()=>{try{D(),await oe()}catch(e){Xe(1,e)}},0);const t=await Promise.all(o);return await fo(t),await Pe.dotnetReady.promise,await he(null===(e=ke.config.resources)||void 0===e?void 0:e.modulesAfterRuntimeReady),await be("onRuntimeReady",[Fe.api]),Oe}()}function uo(){const e=Y("js-module-runtime"),o=Y("js-module-native");if(no&&ro)return[no,ro,so];"object"==typeof e.moduleExports?no=e.moduleExports:(ke.diagnosticTracing&&b(`Attempting to import '${e.resolvedUrl}' for ${e.name}`),no=import(/*! webpackIgnore: true */e.resolvedUrl)),"object"==typeof o.moduleExports?ro=o.moduleExports:(ke.diagnosticTracing&&b(`Attempting to import '${o.resolvedUrl}' for ${o.name}`),ro=import(/*! webpackIgnore: true */o.resolvedUrl));const t=X("js-module-diagnostics");return t&&("object"==typeof t.moduleExports?so=t.moduleExports:(ke.diagnosticTracing&&b(`Attempting to import '${t.resolvedUrl}' for ${t.name}`),so=import(/*! webpackIgnore: true */t.resolvedUrl))),[no,ro,so]}async function fo(e){const{initializeExports:o,initializeReplacements:t,configureRuntimeStartup:n,configureEmscriptenStartup:r,configureWorkerStartup:s,setRuntimeGlobals:i,passEmscriptenInternals:a}=e[0],{default:l}=e[1],c=e[2];i(Fe),o(Fe),c&&c.setRuntimeGlobals(Fe),await n(ze),ke.runtimeModuleLoaded.promise_control.resolve(),l(()=>(Object.assign(ze,{__dotnet_runtime:{initializeReplacements:t,configureEmscriptenStartup:r,configureWorkerStartup:s,passEmscriptenInternals:a}}),ze)).catch(e=>{if(e.message&&e.message.toLowerCase().includes("out of memory"))throw new Error(".NET runtime has failed to start, because too much memory was requested. Please decrease the memory by adjusting EmccMaximumHeapSize.");throw e})}Ce&&async function(){(function(){const e=new MessageChannel,o=e.port1,t=e.port2;o.addEventListener("message",e=>{!function(e){const o=JSON.parse(e.config),t=JSON.parse(e.monoThreadInfo);ze.config=o,ze.wasmModule=e.wasmModule,ze.wasmMemory=e.wasmMemory,ze.handlers=e.handlers,io?ke.diagnosticTracing&&b("mono config already received"):(ye(ke.config,o),Pe.monoThreadInfo=t,Ae(),ke.diagnosticTracing&&b("mono config received"),io=!0,ke.afterConfigLoaded.promise_control.resolve(ke.config),Me&&o.forwardConsole&&void 0!==globalThis.WebSocket&&ke.setup_proxy_console("worker-idle",console,globalThis.location.origin))}(e.data),o.close(),t.close()},{once:!0}),o.start(),self.postMessage({[a]:{monoCmd:"preload",port:t}},[t])})(),await ke.afterConfigLoaded.promise,function(){const e=ke.config;e.assets||We(!1,"config.assets must be defined");for(const o of e.assets)K(o),q[o.behavior]&&N.push(o)}();const e=uo(),o=await Promise.all(e);return globalThis.name="em-pthread",await fo(o),ke.config.exitOnUnhandledError&&He(),Ge(),Me&&ke.config.forwardConsole&&void 0!==globalThis.WebSocket&&x("main",globalThis.console,globalThis.location.origin),await S(ze),await oe(),self.dispatchEvent(new MessageEvent("message",{data:{cmd:1,handlers:ze.handlers,wasmMemory:ze.wasmMemory,wasmModule:ze.wasmModule}})),ze}().catch(e=>Xe(1,e));const mo=new class{withModuleConfig(e){try{return ve(ze,e),this}catch(e){throw Xe(1,e),e}}withInterpreterPgo(e,o){try{return ye(Ne,{interpreterPgo:e,interpreterPgoSaveDelay:o}),Ne.runtimeOptions?Ne.runtimeOptions.push("--interp-pgo-recording"):Ne.runtimeOptions=["--interp-pgo-recording"],this}catch(e){throw Xe(1,e),e}}withConfig(e){try{return ye(Ne,e),this}catch(e){throw Xe(1,e),e}}withConfigSrc(e){return this}withVirtualWorkingDirectory(e){try{return e&&"string"==typeof e||We(!1,"must be directory path"),ye(Ne,{virtualWorkingDirectory:e}),this}catch(e){throw Xe(1,e),e}}withEnvironmentVariable(e,o){try{const t={};return t[e]=o,ye(Ne,{environmentVariables:t}),this}catch(e){throw Xe(1,e),e}}withEnvironmentVariables(e){try{return e&&"object"==typeof e||We(!1,"must be dictionary object"),ye(Ne,{environmentVariables:e}),this}catch(e){throw Xe(1,e),e}}withDiagnosticTracing(e){try{return"boolean"!=typeof e&&We(!1,"must be boolean"),ye(Ne,{diagnosticTracing:e}),this}catch(e){throw Xe(1,e),e}}withDebugging(e){try{return null!=e&&"number"==typeof e||We(!1,"must be number"),ye(Ne,{debugLevel:e}),this}catch(e){throw Xe(1,e),e}}withApplicationArguments(...e){try{return e&&Array.isArray(e)||We(!1,"must be array of strings"),ye(Ne,{applicationArguments:e}),this}catch(e){throw Xe(1,e),e}}withRuntimeOptions(e){try{return e&&Array.isArray(e)||We(!1,"must be array of strings"),Ne.runtimeOptions?Ne.runtimeOptions.push(...e):Ne.runtimeOptions=e,this}catch(e){throw Xe(1,e),e}}withMainAssembly(e){try{return ye(Ne,{mainAssemblyName:e}),this}catch(e){throw Xe(1,e),e}}withApplicationArgumentsFromQuery(){try{if(!globalThis.window)throw new Error("Missing window to the query parameters from");if(void 0===globalThis.URLSearchParams)throw new Error("URLSearchParams is supported");const e=new URLSearchParams(globalThis.window.location.search).getAll("arg");return this.withApplicationArguments(...e)}catch(e){throw Xe(1,e),e}}withApplicationEnvironment(e){try{return ye(Ne,{applicationEnvironment:e}),this}catch(e){throw Xe(1,e),e}}withApplicationCulture(e){try{return ye(Ne,{applicationCulture:e}),this}catch(e){throw Xe(1,e),e}}withResourceLoader(e){try{return ke.loadBootResource=e,this}catch(e){throw Xe(1,e),e}}async download(){try{await async function(){lo(ze),await Te(ze),ne(),D(),oe(),await ke.allDownloadsFinished.promise}()}catch(e){throw Xe(1,e),e}}async create(){try{return this.instance||(this.instance=await async function(){return await co(ze),Fe.api}()),this.instance}catch(e){throw Xe(1,e),e}}run(){return this.runMainAndExit()}async runMainAndExit(){try{return ze.config||We(!1,"Null moduleConfig.config"),this.instance||await this.create(),this.instance.runMainAndExit()}catch(e){throw Xe(1,e),e}}async runMain(){try{return ze.config||We(!1,"Null moduleConfig.config"),this.instance||await this.create(),this.instance.runMain()}catch(e){throw Xe(1,e),e}}},go=Xe,po=co;Se||"function"==typeof globalThis.URL||We(!1,"This browser/engine doesn't support URL API. Please use a modern version."),"function"!=typeof globalThis.BigInt64Array&&We(!1,"This browser/engine doesn't support BigInt64Array API. Please use a modern version. See also https://learn.microsoft.com/aspnet/core/blazor/supported-platforms"),globalThis.performance&&"function"==typeof globalThis.performance.now||We(!1,"This browser/engine doesn't support performance.now. Please use a modern version."),Se||globalThis.crypto&&"object"==typeof globalThis.crypto.subtle||We(!1,"This engine doesn't support crypto.subtle. Please use a modern version."),Se||globalThis.crypto&&"function"==typeof globalThis.crypto.getRandomValues||We(!1,"This engine doesn't support crypto.getRandomValues. Please use a modern version."),Re&&"function"!=typeof process.exit&&We(!1,"This engine doesn't support process.exit. Please use a modern version."),mo.withConfig(/*json-start*/{
  "mainAssemblyName": "SkiaFiddle",
  "resources": {
    "hash": "sha256-1EvaBJKWDJexsYP2zDtHol9X6aqBPMEFTbH+x5BrxC4=",
    "jsModuleNative": [
      {
        "name": "dotnet.native.ejoy6nuj93.js"
      }
    ],
    "jsModuleRuntime": [
      {
        "name": "dotnet.runtime.er77secmon.js"
      }
    ],
    "wasmNative": [
      {
        "name": "dotnet.native.uob2f4q663.wasm",
        "hash": "sha256-rsZbJ7de90tXRK+5AFoh/s7C/6YEz7WDuUn6pS4VE0c=",
        "cache": "force-cache"
      }
    ],
    "icu": [
      {
        "virtualPath": "icudt_CJK.dat",
        "name": "icudt_CJK.5lgyv9xn0b.dat",
        "hash": "sha256-eZuX0pntrUwNrAmFCMwpxJjFA3/Myi/rW2x9mEZ+Mbg=",
        "cache": "force-cache"
      },
      {
        "virtualPath": "icudt_EFIGS.dat",
        "name": "icudt_EFIGS.xyuimhy3ww.dat",
        "hash": "sha256-SQcxb+bdx2UXUCU9tFdOWCr4Ctk64xghCnr0JGLWWKQ=",
        "cache": "force-cache"
      },
      {
        "virtualPath": "icudt_no_CJK.dat",
        "name": "icudt_no_CJK.h0en30vv0c.dat",
        "hash": "sha256-T8YllylpxyWp9Aq4AiF+BMAxKXqYyzWB9RA5RqY19vs=",
        "cache": "force-cache"
      }
    ],
    "coreAssembly": [
      {
        "payloadSize": 2898512,
        "virtualPath": "System.Private.CoreLib.wasm",
        "name": "System.Private.CoreLib.czl233p2s7.wasm",
        "hash": "sha256-yLpbTQ/BYApZHGPLtYNdS9Ru54hTeJ32D9Bjd4/Spf8=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 47696,
        "virtualPath": "System.Runtime.InteropServices.JavaScript.wasm",
        "name": "System.Runtime.InteropServices.JavaScript.5y278xl6sa.wasm",
        "hash": "sha256-U/m4YvIwLnXVhpZbzjN2nXWi65jpFfj2rQWab8S0PzU=",
        "cache": "force-cache"
      }
    ],
    "assembly": [
      {
        "payloadSize": 29776,
        "virtualPath": "HarfBuzzSharp.wasm",
        "name": "HarfBuzzSharp.asnfvc1cxz.wasm",
        "hash": "sha256-KmVcE/iNk15xqqEVupqWJYRLhTGmEYPxYHu3+ddoU1k=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 6815824,
        "virtualPath": "Microsoft.CodeAnalysis.CSharp.wasm",
        "name": "Microsoft.CodeAnalysis.CSharp.ai95j3dveg.wasm",
        "hash": "sha256-Yi7Wn+6S/H5UN8sQhQ0Ib96OsZKYW1EYGmiTgY+jCRM=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 3009104,
        "virtualPath": "Microsoft.CodeAnalysis.wasm",
        "name": "Microsoft.CodeAnalysis.081mb0cgcr.wasm",
        "hash": "sha256-sFr6ZfQ9HK1NqCf7NV0opWvKqQk0HVtGXks6uQsTSSg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 11856,
        "virtualPath": "Microsoft.Extensions.Logging.Abstractions.wasm",
        "name": "Microsoft.Extensions.Logging.Abstractions.d83kz3ch4p.wasm",
        "hash": "sha256-o8MxsnsfOLHJqh8qM9/GASs2dL8/6KZMwkXo8FW3nvs=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 15952,
        "virtualPath": "Microsoft.Extensions.Logging.wasm",
        "name": "Microsoft.Extensions.Logging.62elo68f0n.wasm",
        "hash": "sha256-bmowrkxukl54b+PAl9xm/GGHQPpw0eet5INVioyK0pQ=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 6224,
        "virtualPath": "Microsoft.Extensions.Options.wasm",
        "name": "Microsoft.Extensions.Options.ipigkpc612.wasm",
        "hash": "sha256-SmUmBJfzAEWhfqQcDCzYHtnNIRMh304MQ92EzU5tp8w=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5279824,
        "virtualPath": "MonacoEditorComponent.wasm",
        "name": "MonacoEditorComponent.gjaebc4hvr.wasm",
        "hash": "sha256-JLjSZVXf2RGLW6zstQAetTdYbwZosm+TH4tbxlZQQek=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 8272,
        "virtualPath": "Nito.AsyncEx.Coordination.wasm",
        "name": "Nito.AsyncEx.Coordination.dbowbhm806.wasm",
        "hash": "sha256-540UkerDV2/qDuQ3SaUMAUQFqzheWzOeG3y2mF/DonE=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5200,
        "virtualPath": "Nito.AsyncEx.Tasks.wasm",
        "name": "Nito.AsyncEx.Tasks.mv1fo6y00v.wasm",
        "hash": "sha256-vjiScmQz/EDvIGjpACkZSo1nWpvJpfPppcZPIvL7/bw=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 12880,
        "virtualPath": "Nito.Collections.Deque.wasm",
        "name": "Nito.Collections.Deque.q4nhhx3ehr.wasm",
        "hash": "sha256-WhSRBwngJ188nnoHrpDLDeCGlR11lTQnVdQYboaXTYE=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5712,
        "virtualPath": "Nito.Disposables.wasm",
        "name": "Nito.Disposables.4j0zr6ntwo.wasm",
        "hash": "sha256-kI/rWwUo9j7qwSlo9Xth4fUOJ/8Pt2Hu3qmVZLh7zb0=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 8272,
        "virtualPath": "Silk.NET.Core.wasm",
        "name": "Silk.NET.Core.nairldb7wy.wasm",
        "hash": "sha256-X455G7Do43NARxeY//vNAJtEICQ0f4lXBwpx3oIWZ6c=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 9808,
        "virtualPath": "Silk.NET.WebGPU.Extensions.WGPU.wasm",
        "name": "Silk.NET.WebGPU.Extensions.WGPU.kulvqo5f4y.wasm",
        "hash": "sha256-XErdckRbZ3MJDsNv88DpC00mFxzRXBnq730xYYMDFNc=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 76880,
        "virtualPath": "Silk.NET.WebGPU.wasm",
        "name": "Silk.NET.WebGPU.bgu29tsu73.wasm",
        "hash": "sha256-VXwenmUSPuTb0TFCmcl+PB/8N0DDnNeZid8MaZ7syVg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 10366032,
        "virtualPath": "SkiaFiddle.wasm",
        "name": "SkiaFiddle.cbq27ujk2a.wasm",
        "hash": "sha256-SD+Gd55rHluCe+jxeKxD3iiBFDXB4jBmTYfs/3vlVrw=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5712,
        "virtualPath": "SkiaSharp.Views.Windows.wasm",
        "name": "SkiaSharp.Views.Windows.1gus66yci6.wasm",
        "hash": "sha256-IUeD5tw6xKscmW9LM7Y4e2cdkkUDHsgDFzf0BKk/ed4=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 580688,
        "virtualPath": "SkiaSharp.wasm",
        "name": "SkiaSharp.lhieg1ti7e.wasm",
        "hash": "sha256-56bsaYnSbeKK6D/eHstPsH5wi1wmlxWAbSWpulKLpZ0=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 17488,
        "virtualPath": "StreamJsonRpc.wasm",
        "name": "StreamJsonRpc.44swyxc9ph.wasm",
        "hash": "sha256-VNzvsOqwNMQEpdT6NQJ6YmBOI1qUMOfEuTUSGyo+s08=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 8784,
        "virtualPath": "System.Collections.Concurrent.wasm",
        "name": "System.Collections.Concurrent.f34nafd82m.wasm",
        "hash": "sha256-hdWvRjRRvN6g3jCnU8StW8TwjR+NMzh3OfRJ1IVp1pU=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 236112,
        "virtualPath": "System.Collections.Immutable.wasm",
        "name": "System.Collections.Immutable.6c9c4uq6v1.wasm",
        "hash": "sha256-RpbOrESotbRoGl0H0zsPUrD5n9B4QAbtGU/6cY6X4Dc=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 14928,
        "virtualPath": "System.Collections.NonGeneric.wasm",
        "name": "System.Collections.NonGeneric.srrwf53cjt.wasm",
        "hash": "sha256-aNiTKnjVEIr2y2Mvm6C2f2uyvCdN5sknTw7j5oUCAQM=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 15440,
        "virtualPath": "System.Collections.Specialized.wasm",
        "name": "System.Collections.Specialized.y072xivwl8.wasm",
        "hash": "sha256-Esk+aNmZgFx5vHfaxelBbQNksUkASEoThP0CxTC+mmM=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 73296,
        "virtualPath": "System.Collections.wasm",
        "name": "System.Collections.djk0f7u1lx.wasm",
        "hash": "sha256-+XK26dyjeodKfh7CCyPhf/OpY/WjLdEcM+Ykq9T3KCE=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 8784,
        "virtualPath": "System.ComponentModel.Primitives.wasm",
        "name": "System.ComponentModel.Primitives.joag0acvs5.wasm",
        "hash": "sha256-E4LEGBQTL+ITHla5FkD8mofCUIEJJwHbE5eJBZSJfYU=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 90192,
        "virtualPath": "System.ComponentModel.TypeConverter.wasm",
        "name": "System.ComponentModel.TypeConverter.2w82se43as.wasm",
        "hash": "sha256-gi0lYIXFeB1AhmodmfTbIz5sV4DerMBwnoWDNY5NmPo=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 4688,
        "virtualPath": "System.ComponentModel.wasm",
        "name": "System.ComponentModel.egcsehyzh2.wasm",
        "hash": "sha256-8j8Ua+rIetzt7pC5c8bRf3ZNnNGTASQHh8LDBcP40ls=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 14928,
        "virtualPath": "System.Console.wasm",
        "name": "System.Console.t7rxz6h43g.wasm",
        "hash": "sha256-CfOEA2hk/qFP3HvYvUNMSd/qFwvJ55xSOhuCYm4h/xk=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 7760,
        "virtualPath": "System.Drawing.Primitives.wasm",
        "name": "System.Drawing.Primitives.dtxc3sudsz.wasm",
        "hash": "sha256-z9aaTvFbRf6WN8LMcFtBw6MsBHKI+UXk6nfEjybZWlw=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 4688,
        "virtualPath": "System.Drawing.wasm",
        "name": "System.Drawing.u0ao8jtkwk.wasm",
        "hash": "sha256-vkyqODWtt9EYcVkEGDHE4R+/j71Pd3NhrOeYDiGhr/8=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 4176,
        "virtualPath": "System.Globalization.wasm",
        "name": "System.Globalization.28py7vyuf9.wasm",
        "hash": "sha256-zmh7rICP1jOXl4ArVRr4V2njQSfDD8tILgdukDdZEQA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 33360,
        "virtualPath": "System.IO.Compression.wasm",
        "name": "System.IO.Compression.4vr5q489ux.wasm",
        "hash": "sha256-sDkM3jy6n97T86T6fafogG27juMIO1US+s3iqrDL8fo=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 24656,
        "virtualPath": "System.IO.MemoryMappedFiles.wasm",
        "name": "System.IO.MemoryMappedFiles.islw0hmwon.wasm",
        "hash": "sha256-UnqDYp+U/9x+YirNONiabDCHr15ECNDq4dTk5qB4Xb4=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5712,
        "virtualPath": "System.IO.Pipelines.wasm",
        "name": "System.IO.Pipelines.b3ldvk867i.wasm",
        "hash": "sha256-+QS6iv9GZUTOhcowOLsE80ufg4lxwptdh1LzVje1kB4=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 22608,
        "virtualPath": "System.Linq.Expressions.wasm",
        "name": "System.Linq.Expressions.354fjcuj4f.wasm",
        "hash": "sha256-Sfp718xJe4HRIKZqAIFjh6TGzIBWbemexHBpcGqXC58=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 89680,
        "virtualPath": "System.Linq.wasm",
        "name": "System.Linq.fkthpjdzcd.wasm",
        "hash": "sha256-EdtB+fJYiKX+ULPxLibzFcuSZIoqWAigFDNKFxJMLic=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 13904,
        "virtualPath": "System.Memory.wasm",
        "name": "System.Memory.xnpotggjht.wasm",
        "hash": "sha256-EyuYrzEcti7JDDFt13wNYNyiSBaD9c7hf9HJVo6VnS4=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 140880,
        "virtualPath": "System.Net.Http.wasm",
        "name": "System.Net.Http.lhbt3k1law.wasm",
        "hash": "sha256-lx0lYG7O+wHFBHS9FGp1Pqi3cbQzrNBcZ8l7RYRLYOI=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 7248,
        "virtualPath": "System.Net.Primitives.wasm",
        "name": "System.Net.Primitives.to3ex8m9d8.wasm",
        "hash": "sha256-LYulGpl+J6x8NkmaplfSBkEJH1zehqJaU5MEyr7Lwag=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 16464,
        "virtualPath": "System.ObjectModel.wasm",
        "name": "System.ObjectModel.yzud4mixdj.wasm",
        "hash": "sha256-0iW3cq1XvkmXIB0FYLX2G5AkphPmpG8B6Kkebuu3OOY=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 69200,
        "virtualPath": "System.Private.Uri.wasm",
        "name": "System.Private.Uri.tciocdt70v.wasm",
        "hash": "sha256-Ex3899u3VgXhcqMNH3J8F+5ijC4Plq0W1Ya5AYmYAKI=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 46672,
        "virtualPath": "System.Private.Xml.Linq.wasm",
        "name": "System.Private.Xml.Linq.1p9r687p7o.wasm",
        "hash": "sha256-KwC5Ec0ZvizOb4FZTQ+5xRcm6DmtzZI4dCFG95oPYOI=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 674384,
        "virtualPath": "System.Private.Xml.wasm",
        "name": "System.Private.Xml.bdr93qblij.wasm",
        "hash": "sha256-z21nOG8wZLtBNHrL9RMIr8zdXvfnggmHb99JMXTLQ2I=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 476752,
        "virtualPath": "System.Reflection.Metadata.wasm",
        "name": "System.Reflection.Metadata.w731q36cpf.wasm",
        "hash": "sha256-jGwlgYLKzwg9isUXxfU1J53ZwarUH++BoarkBkSFcdg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 113232,
        "virtualPath": "System.Runtime.Numerics.wasm",
        "name": "System.Runtime.Numerics.7d6l2y8nuf.wasm",
        "hash": "sha256-haI5nzpZIx7bbJM9uoS4YLt1DPp9kay98PxeX73H1Pg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5712,
        "virtualPath": "System.Runtime.Serialization.Primitives.wasm",
        "name": "System.Runtime.Serialization.Primitives.3uio68jljt.wasm",
        "hash": "sha256-pTR/XvErf1rEd+8vlEzSWvXAxNJGpHlC/cf659kxMtA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 12368,
        "virtualPath": "System.Security.Claims.wasm",
        "name": "System.Security.Claims.dvq5h6ztma.wasm",
        "hash": "sha256-SRCC9moyJNhbljLs8m3DyPbfXOZm/rZoak7XGi90q8s=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 25680,
        "virtualPath": "System.Security.Cryptography.wasm",
        "name": "System.Security.Cryptography.p5exw5l36x.wasm",
        "hash": "sha256-7SniEUEwheQIwWzokqRVBgbTpmRpi6KVJLIi672+s/I=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 699472,
        "virtualPath": "System.Text.Encoding.CodePages.wasm",
        "name": "System.Text.Encoding.CodePages.pxsye48ms7.wasm",
        "hash": "sha256-A9ub34VPg9DQ4mfK+vj1sTkzog3KZfI16nyovY7iIBQ=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 29264,
        "virtualPath": "System.Text.Encodings.Web.wasm",
        "name": "System.Text.Encodings.Web.w86qmgx36a.wasm",
        "hash": "sha256-IIjaCr5EDV8FGEF9q6x0xKXLE6HQNZKLNjBpVSzlWOk=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 311376,
        "virtualPath": "System.Text.Json.wasm",
        "name": "System.Text.Json.zf8dg88rrc.wasm",
        "hash": "sha256-ASTj/3+YFnT1+ekOkQHBZUoGaYBQWlHymIh95eDipMY=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 264784,
        "virtualPath": "System.Text.RegularExpressions.wasm",
        "name": "System.Text.RegularExpressions.ochvzfgb76.wasm",
        "hash": "sha256-mMhT6CIcMoEcWUfLENh1jtc3x44zCauaDo7STM7qFFs=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 13904,
        "virtualPath": "System.Threading.Tasks.Parallel.wasm",
        "name": "System.Threading.Tasks.Parallel.v22awuqg10.wasm",
        "hash": "sha256-+d64VgcZWquC9J/aGc3DG8UD9lKsg79/QAa8BoD4olk=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 10320,
        "virtualPath": "System.Web.HttpUtility.wasm",
        "name": "System.Web.HttpUtility.8ndy3heo60.wasm",
        "hash": "sha256-bN82LBMPnx73YW0El+QTlKaVz1cooL4E7Ln98By3af8=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 4176,
        "virtualPath": "System.Xml.Linq.wasm",
        "name": "System.Xml.Linq.534ec4df8d.wasm",
        "hash": "sha256-z0fyOcP8R8aMowHeAE9txTWFJTgfgqBkPaaf9aUNWKg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 4688,
        "virtualPath": "System.wasm",
        "name": "System.39daekcuv4.wasm",
        "hash": "sha256-acAtsL5QPwyqiXCwBuouC6GznfXzdKlfi7qBwOaZJyA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 7760,
        "virtualPath": "Uno.Core.Extensions.Logging.Singleton.wasm",
        "name": "Uno.Core.Extensions.Logging.Singleton.et3a0bi2j8.wasm",
        "hash": "sha256-0t06s/inSdVwPLJ2Gyy4qmQlaUNTGpmAyQqfiwYGJSE=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 5712,
        "virtualPath": "Uno.Core.Extensions.Logging.wasm",
        "name": "Uno.Core.Extensions.Logging.7g3yj4pl5d.wasm",
        "hash": "sha256-CWdZsE/S1UucIpzY63W292oJnysAYePklElYIeASZSg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 8784,
        "virtualPath": "Uno.Diagnostics.Eventing.wasm",
        "name": "Uno.Diagnostics.Eventing.82dbdow8z2.wasm",
        "hash": "sha256-IFysIAD1VfTYMtWBK8Zb9LRuyGzvldEUVjZYO55GyAc=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 10320,
        "virtualPath": "Uno.Foundation.Logging.wasm",
        "name": "Uno.Foundation.Logging.duimr2d91k.wasm",
        "hash": "sha256-5Vt+aR9K8kt4kEI3Gv6uVDaaONtJDlf9Rzk6DMtT2QI=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 32848,
        "virtualPath": "Uno.Foundation.Runtime.WebAssembly.wasm",
        "name": "Uno.Foundation.Runtime.WebAssembly.wsa6bxljte.wasm",
        "hash": "sha256-MJttOYNXV1QDnggYBwWyVGZEo8Ql5kpOnRlFITgSdvA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 87120,
        "virtualPath": "Uno.Foundation.wasm",
        "name": "Uno.Foundation.w2k95s9doc.wasm",
        "hash": "sha256-6LIJbwYq9WxSsRdDem4leXo8BNRgUI1QqBEFrj3r4HA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 666704,
        "virtualPath": "Uno.UI.Composition.Drawing.wasm",
        "name": "Uno.UI.Composition.Drawing.3pbywe184s.wasm",
        "hash": "sha256-t5dG9OtXSLZv42r3BFUcnXR7pd7gDyB2YcwEE2mutIE=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 141392,
        "virtualPath": "Uno.UI.Composition.Managed.wasm",
        "name": "Uno.UI.Composition.Managed.xoq19mm0qx.wasm",
        "hash": "sha256-YV4LE9qNp8ELPCDXLq5M+UZJKPieaFN6KyRLbLGHBEQ=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 86608,
        "virtualPath": "Uno.UI.Composition.Skia.wasm",
        "name": "Uno.UI.Composition.Skia.yvoafgi6gh.wasm",
        "hash": "sha256-ghS1xmucdpqsay3jZMLbSwopTOSOuRG/r+BU1BENkwk=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 110160,
        "virtualPath": "Uno.UI.Composition.WebGpu.Init.wasm",
        "name": "Uno.UI.Composition.WebGpu.Init.pfew44i6wg.wasm",
        "hash": "sha256-6zoT+uMGbPj3401Bi5PSRsyHcRKuvwnRVEz8JI6HY88=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 239696,
        "virtualPath": "Uno.UI.Composition.wasm",
        "name": "Uno.UI.Composition.4ajd0s6g86.wasm",
        "hash": "sha256-JA2uVIugZVuTrVZ2gu8y9lvm5j5uU36iA4C7PIjT/cY=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 26704,
        "virtualPath": "Uno.UI.Dispatching.wasm",
        "name": "Uno.UI.Dispatching.4hhexidhut.wasm",
        "hash": "sha256-+KhPXOC8/uRHQUAl3IWbPsYxySl38pVnf9TtanJNufA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 16976,
        "virtualPath": "Uno.UI.Extras.wasm",
        "name": "Uno.UI.Extras.39v4kjskt5.wasm",
        "hash": "sha256-yQhuHIUVth35erfHSQvRrxxZPb6wbzgoAyxUCLbZ5cc=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 2682448,
        "virtualPath": "Uno.UI.FluentTheme.wasm",
        "name": "Uno.UI.FluentTheme.dajejb8zgx.wasm",
        "hash": "sha256-22dqgLDcRVKgwkxCtQZzPuUnlmvqT3c1lAtN1pqgczM=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 943696,
        "virtualPath": "Uno.UI.Runtime.WebAssembly.Browser.wasm",
        "name": "Uno.UI.Runtime.WebAssembly.Browser.53sp9qpfl1.wasm",
        "hash": "sha256-cfu0O+08dY4TAdQsmTiYkvcbClqtKwWxHYN7ZpCksJQ=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 20560,
        "virtualPath": "Uno.UI.Runtime.wasm",
        "name": "Uno.UI.Runtime.jcehli86k0.wasm",
        "hash": "sha256-4x+4cr/XmidbhrdL5nFcXna9ZrmLuD/eD2eo4j7lcPg=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 7405136,
        "virtualPath": "Uno.UI.wasm",
        "name": "Uno.UI.l8i14r52xi.wasm",
        "hash": "sha256-lbIXlhYU1AF/7t/snF/2wvGLppzKS/sS5lP6x9bMQPA=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 556624,
        "virtualPath": "Uno.WinRT.wasm",
        "name": "Uno.WinRT.bny2djm53c.wasm",
        "hash": "sha256-GeugXWDzIOKzilV372wOvr+gxnE83A7nNE3jcI1J898=",
        "cache": "force-cache"
      },
      {
        "payloadSize": 9808,
        "virtualPath": "Uno.WinUI.Graphics2DSK.wasm",
        "name": "Uno.WinUI.Graphics2DSK.9jzb59djvs.wasm",
        "hash": "sha256-pQFa+jIxqEZvSEljchgKBMXT9Bpd7hN1l+nvlp73j0g=",
        "cache": "force-cache"
      }
    ],
    "satelliteResources": {
      "cs": [
        {
          "payloadSize": 435280,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.jcukre70xk.wasm",
          "hash": "sha256-XcYtG4M4QoWXX0EBe60Jk0lQjt5Fb6QkTds/JYZKRjQ=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 29776,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.an2e7m9gxd.wasm",
          "hash": "sha256-GuxHobjsRg+T6XkC6cxC+MFvLl/HgX1f+mDbH11Emes=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 15952,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.0cfhsyx1z7.wasm",
          "hash": "sha256-4BsS8QAznlBl+OWfAElUDH/+g7se/jBDwFvpEc+oNTU=",
          "cache": "force-cache"
        }
      ],
      "de": [
        {
          "payloadSize": 466000,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.3jyv2u9vrp.wasm",
          "hash": "sha256-j4ppXvW+kjVuEsAOT7hmaFNwRBmBl6j13yWbKP04pV0=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 31312,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.8lnfh6680r.wasm",
          "hash": "sha256-LA53OS55Ayxqag5hIc/axrZfDFsgFQrBMVWxGXWQVVA=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16976,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.4vrm6sjt38.wasm",
          "hash": "sha256-cKNN2QOorFmdbpzRn2xZMn1uD9O0OCUHcZVZ4db6xmw=",
          "cache": "force-cache"
        }
      ],
      "es": [
        {
          "payloadSize": 455760,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.ghief69le2.wasm",
          "hash": "sha256-FGxzXJROGl0sDK90s5VH3BAYWk0Qpb+SYB68WINbhv4=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 30800,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.lji3ibalvu.wasm",
          "hash": "sha256-X0EimYwoxs3Wcme3qmRlF3LnoLdhCPnTeXC7ArORaq8=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16464,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.qvgcoy7qms.wasm",
          "hash": "sha256-drALSMt7e0lREftg50TzLks48jLIP2qKx/2xH5EFN+c=",
          "cache": "force-cache"
        }
      ],
      "fr": [
        {
          "payloadSize": 469072,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.56z3p6p4n2.wasm",
          "hash": "sha256-zfVTeMz5lnhy09/BB7h4HpsN2poQtPWyYfj7Ac6WtF0=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 31312,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.q9mpwmo6x0.wasm",
          "hash": "sha256-AouvfuPNDS6nKL+jRrHFF7LfNNtMyVnAFy2k3xieYHs=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16976,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.nfmw4xj8tx.wasm",
          "hash": "sha256-kxGO2mewKjQme005AFTMnpuFCn1xDljlTJRoYcmv+Ko=",
          "cache": "force-cache"
        }
      ],
      "it": [
        {
          "payloadSize": 461904,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.9u9w7hg7h4.wasm",
          "hash": "sha256-0QR1edMNqWMXrgpqroPW68rJ5UcBy6myaLrDFuyw12A=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 31312,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.wv80c7t7eb.wasm",
          "hash": "sha256-/MSQhM5+DFd9UN04FEi9WZbqcfyRSdKC9S0e0I5Y03Q=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16976,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.kzjq22hqog.wasm",
          "hash": "sha256-UP4pD9sJVaaioVyLqNh498VSuDSG2492vukPSBeLRw8=",
          "cache": "force-cache"
        }
      ],
      "ja": [
        {
          "payloadSize": 510544,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.6ppgyu1r5n.wasm",
          "hash": "sha256-GlAThkmXZPxT/J0LnOwYytauA/cltgLJ8KX8e7iT4Ig=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 33872,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.qlkfk423te.wasm",
          "hash": "sha256-8uV7KtGs7J+oy5qmxkglCJUTJxYr1BrBYnInSwxXPsU=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 18512,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.la9aiq1ypv.wasm",
          "hash": "sha256-jdfhRBxs10Fd0WihZYmRFx7FPhZhPYC0Vvp9DpTAGoM=",
          "cache": "force-cache"
        }
      ],
      "ko": [
        {
          "payloadSize": 467024,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.laiwrv8hsr.wasm",
          "hash": "sha256-Y0QoUfLSbc6e+gNJH7aJtnFuJCUpN2jIeAJIEl9XKQI=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 31312,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.pj44em00g1.wasm",
          "hash": "sha256-+ynoZ/bsEuKiDFp4G938zDD2XGNhukd4gWiPUlvariY=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16976,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.y42kxd5leu.wasm",
          "hash": "sha256-0uzigevbzuB0X1R9JKTR8q++GuzVzmLU6DgH53vSNbc=",
          "cache": "force-cache"
        }
      ],
      "pl": [
        {
          "payloadSize": 468560,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.0qvzy3ugss.wasm",
          "hash": "sha256-qEbruJxy1PGXnRdzwNNb+aK9baS2Vx6U0YeOr3AXp0s=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 31312,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.fysdbit863.wasm",
          "hash": "sha256-1xZcMLLYS5oaQF7A1hqTxHGh9bU2vP4ImL7YO7UXGbk=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16464,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.1i6un9mbm8.wasm",
          "hash": "sha256-adcQ5/hOtcVrBlQURnuHQCXD/UVZPerRBNV/FvxpISQ=",
          "cache": "force-cache"
        }
      ],
      "pt-BR": [
        {
          "payloadSize": 447568,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.dlzdonbj79.wasm",
          "hash": "sha256-cTmVFiKediRM2yvUAEnbwCnK0e3f5DxWzepdPMLiO2w=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 30288,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.7kgkfud34b.wasm",
          "hash": "sha256-18fsPg4eQGZ+OA7ee/iXMZC/uVY+pKdLjh/1vTiR+nM=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 16464,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.so98m08jug.wasm",
          "hash": "sha256-DPneey2SyXJQkwuBOnBydarphEoQazLYEdBomRTMS3w=",
          "cache": "force-cache"
        }
      ],
      "ru": [
        {
          "payloadSize": 618576,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.zzjlssrgi4.wasm",
          "hash": "sha256-f5Tj9J6EcN8OQ45T3pn0tCDoY8WLWPQGa4REqRGqDXU=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 39504,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.3uc1ytmwrf.wasm",
          "hash": "sha256-O01Xie5101JI3CZfOH5BnDTyez5JFFxUHfG0qZ5Mnnc=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 20560,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.wfs0ptgf09.wasm",
          "hash": "sha256-/Jyw2zDdAvApUY8F8mcasfsp+wIZYVpmiLBuhBe3HtM=",
          "cache": "force-cache"
        }
      ],
      "tr": [
        {
          "payloadSize": 442448,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.fuu80wn19m.wasm",
          "hash": "sha256-2YELrW6WTLi74Nxq8FvC6dI5TR2ocGk8VHgK5QdqaZU=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 30288,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.0p9fckt6kt.wasm",
          "hash": "sha256-LHUKYaALaNnY66D8Wn3QcJQGalNve/v+3L9iyh+lY7I=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 15952,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.88vuxtf12r.wasm",
          "hash": "sha256-aIEZQE1yFeLTNZyOjoQrlWJfUypNcVzKUUZ96CVBcNc=",
          "cache": "force-cache"
        }
      ],
      "zh-Hans": [
        {
          "payloadSize": 393296,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.p95qslkopq.wasm",
          "hash": "sha256-Le2T+NI/Tb9bCMQMRf690rH3XIrr3WLQ8wZ98ntKL+U=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 27216,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.0ewzzo2p1h.wasm",
          "hash": "sha256-uFGhinu/fDNUfKpf1IIGjQE9MhZ3RxDGQjUP3F9xo/s=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 14928,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.al0skmpf8b.wasm",
          "hash": "sha256-/u2wihqI8UQtmu7qJPevYpOQmepMhkhNYMcN/5bIBkM=",
          "cache": "force-cache"
        }
      ],
      "zh-Hant": [
        {
          "payloadSize": 393296,
          "virtualPath": "Microsoft.CodeAnalysis.CSharp.resources.wasm",
          "name": "Microsoft.CodeAnalysis.CSharp.resources.d8rimmm4d3.wasm",
          "hash": "sha256-o1e3NED74I7chKFKIonJzGZMIF8ug5b7yZ0wIpl8RJM=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 27728,
          "virtualPath": "Microsoft.CodeAnalysis.resources.wasm",
          "name": "Microsoft.CodeAnalysis.resources.kfiyqn8z9u.wasm",
          "hash": "sha256-0OczqNdZixoeoOP6TR9XWEXe5Wogz99Vp3QY5fFHMFc=",
          "cache": "force-cache"
        },
        {
          "payloadSize": 14928,
          "virtualPath": "StreamJsonRpc.resources.wasm",
          "name": "StreamJsonRpc.resources.3rpnxp6g9i.wasm",
          "hash": "sha256-4fhnYViS+WDnw3qForWOPcJX444/gmkxkm+aRGqChjE=",
          "cache": "force-cache"
        }
      ]
    }
  },
  "debugLevel": 0,
  "globalizationMode": "sharded",
  "runtimeConfig": {
    "runtimeOptions": {
      "configProperties": {
        "Is_System_Dynamic_DynamicObject_Available": false,
        "Is_System_Dynamic_ExpandoObject_Available": false,
        "Uno.UI.EnableDynamicDataTemplateUpdate": false,
        "Uno.UI.EnableAlcAppSupport": false,
        "Microsoft.Extensions.DependencyInjection.VerifyOpenGenericServiceTrimmability": true,
        "System.ComponentModel.DefaultValueAttribute.IsSupported": false,
        "System.ComponentModel.Design.IDesignerHost.IsSupported": false,
        "System.ComponentModel.TypeConverter.EnableUnsafeBinaryFormatterInDesigntimeLicenseContextSerialization": false,
        "System.ComponentModel.TypeDescriptor.IsComObjectDescriptorSupported": false,
        "System.Data.DataSet.XmlSerializationIsSupported": false,
        "System.Diagnostics.Debugger.IsSupported": false,
        "System.Diagnostics.Metrics.Meter.IsSupported": false,
        "System.Diagnostics.Tracing.EventSource.IsSupported": false,
        "System.Globalization.Invariant": false,
        "System.TimeZoneInfo.Invariant": false,
        "System.Linq.Enumerable.IsSizeOptimized": true,
        "System.Net.Http.EnableActivityPropagation": false,
        "System.Net.Http.WasmEnableStreamingResponse": true,
        "System.Net.SocketsHttpHandler.Http3Support": false,
        "System.Reflection.Metadata.MetadataUpdater.IsSupported": false,
        "System.Resources.ResourceManager.AllowCustomResourceTypes": false,
        "System.Resources.UseSystemResourceKeys": true,
        "System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported": true,
        "System.Runtime.InteropServices.BuiltInComInterop.IsSupported": false,
        "System.Runtime.InteropServices.EnableConsumingManagedCodeFromNativeHosting": false,
        "System.Runtime.InteropServices.EnableCppCLIHostActivation": false,
        "System.Runtime.InteropServices.Marshalling.EnableGeneratedComInterfaceComImportInterop": false,
        "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization": false,
        "System.StartupHookProvider.IsSupported": false,
        "System.Text.Encoding.EnableUnsafeUTF7Encoding": false,
        "System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault": false,
        "System.Threading.Thread.EnableAutoreleasePool": false,
        "System.Diagnostics.StackTrace.IsLineNumberSupported": false,
        "System.Runtime.CompilerServices.RuntimeFeature.IsMultithreadingSupported": false
      }
    }
  }
}/*json-end*/);export{po as default,mo as dotnet,go as exit};
