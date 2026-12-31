<script lang="ts">
  import {
    ArrowDownToLine,
    AppWindow,
    Check,
    Clipboard,
    ChevronDown,
    CircleHelp,
    Cpu,
    FileCode2,
    Folder,
    Globe2,
    HardDrive,
    KeyRound,
    Laptop,
    LoaderCircle,
    MonitorCog,
    Plus,
    Search,
    Settings,
    Screwdriver,
    Wrench,
    Zap,
    X,
  } from "@lucide/svelte";
  import {
    categories,
    programTemplate,
    programs,
    type CategoryId,
    type Program,
  } from "./catalog";

  type TopPanel = "office" | "pc" | "settings" | "add" | null;
  type SearchScope = CategoryId | "all";

  let activeCategory: CategoryId = $state("browsers");
  let searchQuery = $state("");
  let selectedIds = $state(new Set<string>());
  let activePanel: TopPanel = $state(null);
  let toast = $state("");
  let busyId = $state("");
  let searchScope: SearchScope = $state("all");
  let searchScopeMenuOpen = $state(false);
  let searchInput: HTMLInputElement;

  const filteredPrograms = $derived(
    programs.filter((program) => {
      const scope = searchQuery.trim() ? searchScope : activeCategory;
      const matchesCategory = scope === "all" || program.category === scope;
      const term = searchQuery.trim().toLocaleLowerCase();
      return (
        matchesCategory &&
        (!term ||
          program.name.toLocaleLowerCase().includes(term) ||
          program.description.toLocaleLowerCase().includes(term))
      );
    }),
  );

  const selectedPrograms = $derived(
    programs.filter((program) => selectedIds.has(program.id)),
  );
  const selectedSize = $derived(
    selectedPrograms.reduce((total, program) => total + program.sizeBytes, 0),
  );
  const selectedCategory = $derived.by(() => {
    const firstProgram = selectedPrograms[0];
    if (
      !firstProgram ||
      !selectedPrograms.every((program) => program.category === firstProgram.category)
    ) {
      return "apps";
    }
    return categoryLabel(firstProgram.category).toLocaleLowerCase();
  });

  function formatSize(sizeBytes: number): string {
    if (sizeBytes <= 0) return "Size unavailable";
    return sizeBytes >= 1024 ** 3
      ? `${(sizeBytes / 1024 ** 3).toFixed(1)} GB`
      : `${(sizeBytes / 1024 ** 2).toFixed(1)} MB`;
  }

  function toggleSelected(id: string): void {
    const next = new Set(selectedIds);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    selectedIds = next;
  }

  function showToast(message: string): void {
    toast = message;
    window.setTimeout(() => {
      if (toast === message) toast = "";
    }, 3200);
  }

  async function installProgram(program: Program): Promise<void> {
    if (busyId) return;
    busyId = program.id;
    try {
      const { invoke, isTauri } = await import("@tauri-apps/api/core");
      if (!isTauri()) {
        showToast("Downloads are available in the Programs Hub desktop app.");
        return;
      }
      const result = await invoke<{ path: string; launched: boolean }>(
        "install_program",
        { programId: program.id },
      );
      showToast(
        result.launched
          ? `${program.name} installer started.`
          : `Downloaded ${program.name} to ${result.path}.`,
      );
    } catch (error) {
      showToast(`Could not install ${program.name}: ${String(error)}`);
    } finally {
      busyId = "";
    }
  }

  async function installSelected(): Promise<void> {
    if (!selectedPrograms.length || busyId) return;
    for (const program of selectedPrograms) {
      await installProgram(program);
    }
    selectedIds = new Set();
  }

  function setCategory(id: CategoryId): void {
    activeCategory = id;
    searchScopeMenuOpen = false;
  }

  function setSearchScope(scope: SearchScope): void {
    searchScope = scope;
    if (scope !== "all") activeCategory = scope;
    searchScopeMenuOpen = false;
  }

  function openPanel(panel: TopPanel): void {
    activePanel = panel;
  }

  function categoryCount(id: CategoryId): number {
    return programs.filter((program) => program.category === id).length;
  }

  async function copyProgramTemplate(): Promise<void> {
    try {
      await navigator.clipboard.writeText(programTemplate);
      showToast("Program template copied. Add it to src/catalog.json.");
    } catch (error) {
      showToast(`Could not copy the template: ${String(error)}`);
    }
  }

  const categoryLabel = (id: CategoryId): string =>
    categories.find((category) => category.id === id)?.label ?? id;
</script>

<svelte:window
  onkeydown={(event) => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "f") {
      event.preventDefault();
      searchInput?.focus();
    }
    if (
      (event.ctrlKey || event.metaKey) &&
      event.shiftKey &&
      event.key.toLowerCase() === "a"
    ) {
      event.preventDefault();
      activePanel = "add";
    }
    if (event.key === "Escape") {
      activePanel = null;
      searchScopeMenuOpen = false;
    }
  }}
/>

<svelte:head>
  <title>Programs Hub v2.0</title>
  <meta
    name="description"
    content="A faster, modern home for your Windows apps, drivers, and system tools."
  />
</svelte:head>

<div class="app-shell">
  <svg class="ambient-lines" viewBox="0 0 1440 180" preserveAspectRatio="none" aria-hidden="true">
    <defs>
      <linearGradient id="wave-stroke" x1="0" x2="1">
        <stop stop-color="#83a9e5" stop-opacity=".08" />
        <stop offset=".22" stop-color="#a4c6fa" stop-opacity=".35" />
        <stop offset=".5" stop-color="#779bd0" stop-opacity=".13" />
        <stop offset=".78" stop-color="#a7c8fa" stop-opacity=".31" />
        <stop offset="1" stop-color="#7d9fd5" stop-opacity=".1" />
      </linearGradient>
      <filter id="wave-glow" x="-10%" y="-40%" width="120%" height="180%">
        <feGaussianBlur stdDeviation="3" />
      </filter>
    </defs>
    <path
      d="M-20 25 C78 28 75 118 182 124 C277 129 292 62 382 65 C481 69 495 111 593 94 C690 77 715 47 799 62 C884 78 920 128 1009 119 C1094 110 1116 52 1202 59 C1298 67 1314 128 1460 112"
      fill="none"
      stroke="url(#wave-stroke)"
      stroke-width="7"
      filter="url(#wave-glow)"
      opacity=".28"
    />
    <path
      d="M-20 25 C78 28 75 118 182 124 C277 129 292 62 382 65 C481 69 495 111 593 94 C690 77 715 47 799 62 C884 78 920 128 1009 119 C1094 110 1116 52 1202 59 C1298 67 1314 128 1460 112"
      fill="none"
      stroke="url(#wave-stroke)"
      stroke-width="1.2"
    />
    <path
      d="M-30 48 C70 55 104 146 205 147 C300 148 332 86 420 85 C510 84 527 127 614 115 C710 102 728 74 808 82 C895 91 926 149 1027 145 C1127 141 1146 82 1232 83 C1320 84 1350 137 1470 126"
      fill="none"
      stroke="#7798cb"
      stroke-opacity=".12"
      stroke-width="1"
    />
    <path
      d="M-30 8 C82 13 112 93 197 100 C292 108 313 46 406 48 C497 50 530 92 617 79 C706 66 734 34 819 48 C904 62 931 112 1022 107 C1114 102 1141 43 1221 49 C1317 56 1353 111 1470 96"
      fill="none"
      stroke="#7899cc"
      stroke-opacity=".1"
      stroke-width="1"
    />
    <circle cx="80" cy="104" r="1.5" fill="#a9c9f5" fill-opacity=".38" />
    <circle cx="250" cy="104" r="1" fill="#a9c9f5" fill-opacity=".32" />
    <circle cx="436" cy="58" r="1.5" fill="#a9c9f5" fill-opacity=".35" />
    <circle cx="737" cy="49" r="1" fill="#a9c9f5" fill-opacity=".32" />
    <circle cx="1092" cy="83" r="1.5" fill="#a9c9f5" fill-opacity=".35" />
    <circle cx="1368" cy="111" r="1" fill="#a9c9f5" fill-opacity=".3" />
  </svg>
  <div class="app-frame">
    <header class="topbar">
      <button class="brand" aria-label="Programs Hub home" onclick={() => setCategory("browsers")}>
        <span class="brand-mark"><img src="/app-icon.svg" alt="" /></span>
        <span class="brand-copy">
          <strong>PROGRAMS HUB</strong>
          <span class="brand-version">v2.0</span>
          <span class="brand-credit">Created by AlikaTbiliski</span>
        </span>
      </button>

      <div class="search-box">
        <Search size={18} strokeWidth={1.8} />
        <input
          bind:value={searchQuery}
          placeholder="Type to search, install, or run... (Ctrl + F)"
          aria-label="Search apps, tools, and tweaks"
          bind:this={searchInput}
        />
        <button
          class="search-filter"
          aria-expanded={searchScopeMenuOpen}
          aria-label={`Search scope: ${searchScope === "all" ? "All" : categoryLabel(searchScope)}`}
          onclick={() => (searchScopeMenuOpen = !searchScopeMenuOpen)}
        >
          {searchScope === "all" ? "All" : categoryLabel(searchScope)} <ChevronDown size={13} />
        </button>
        {#if searchScopeMenuOpen}
          <div class="search-filter-menu">
            <button onclick={() => setSearchScope("all")}>All</button>
            {#each categories as category}
              <button onclick={() => setSearchScope(category.id)}>{category.label}</button>
            {/each}
          </div>
        {/if}
      </div>

      <div class="top-actions">
        <button class="quick-action" onclick={() => openPanel("office")}>
          <Folder size={15} /> <span>Office</span>
        </button>
        <button class="quick-action" onclick={() => openPanel("pc")}>
          <Laptop size={15} /> <span>PC Specs</span>
        </button>
        <button class="icon-action" aria-label="Settings" onclick={() => openPanel("settings")}>
          <Settings size={17} />
        </button>
        <div class="activation-pill">
          <KeyRound size={14} strokeWidth={1.8} />
          <span>Activation: Active</span>
          <Check size={13} strokeWidth={2.5} />
          <ChevronDown size={13} />
        </div>
      </div>
    </header>

    <main>
      <nav class="category-nav" aria-label="App categories">
        {#each categories as category}
          <button
            class={`category-tab ${activeCategory === category.id ? "active" : ""}`}
            onclick={() => setCategory(category.id)}
            aria-pressed={activeCategory === category.id}
          >
            <span class="category-glyph">
                  {#if category.id === "browsers"}<Globe2 size={23} strokeWidth={1.8} />
                  {:else if category.id === "software"}<AppWindow size={23} strokeWidth={1.8} />
                  {:else if category.id === "utilities"}
                    <span class="tools-glyph" aria-hidden="true">
                      <Wrench size={23} strokeWidth={1.8} />
                      <Screwdriver size={23} strokeWidth={1.8} />
                    </span>
                  {:else if category.id === "drivers"}<Cpu size={23} strokeWidth={1.8} />
                  {:else}
                    <span class="tools-glyph" aria-hidden="true">
                      <Wrench size={23} strokeWidth={1.8} />
                      <Screwdriver size={23} strokeWidth={1.8} />
                    </span>
                  {/if}
            </span>
            <span class="category-label">{category.label}</span>
                <span class="category-count">{categoryCount(category.id)}</span>
            {#if activeCategory === category.id}<span class="tab-indicator"></span>{/if}
          </button>
        {/each}
      </nav>

      {#if filteredPrograms.length}
        <section class="program-grid" aria-label="Programs">
          {#each filteredPrograms as program (program.id)}
            <article class={`program-card ${selectedIds.has(program.id) ? "selected" : ""}`}>
              <button
                class="program-select"
                aria-pressed={selectedIds.has(program.id)}
                onclick={() => toggleSelected(program.id)}
              >
                {#if selectedIds.has(program.id)}
                  <span class="selected-badge"><Check size={13} strokeWidth={3} /></span>
                {/if}
                <span class="program-logo" style={`--logo-color: ${program.color}`}>
                  {#if program.iconPath}
                    <img src={program.iconPath} alt="" />
                  {:else}
                    <span>{program.glyph}</span>
                  {/if}
                </span>
                <span class="program-copy">
                  <strong>{program.name}</strong>
                  <span class="program-version">
                    {program.version === "Latest" ? "Latest" : `v${program.version}`}
                  </span>
                  {#if busyId === program.id}
                    <span class="program-description">
                      {formatSize(program.sizeBytes)} · Downloading
                    </span>
                  {:else}
                    <span class="program-description">{program.description}</span>
                  {/if}
                </span>
              </button>
              <button
                class={`install-button ${busyId === program.id ? "installing" : ""}`}
                aria-label={`Install ${program.name}`}
                disabled={!!busyId}
                onclick={() => void installProgram(program)}
              >
                {#if busyId === program.id}
                  <LoaderCircle size={15} class="spin" /> Working
                {:else}
                  <ArrowDownToLine size={15} /> Install
                {/if}
              </button>
            </article>
          {/each}
        </section>
      {:else}
        <section class="empty-state">
          <span><Search size={22} /></span>
          <h3>{searchQuery ? "No matching apps" : "No apps in this category yet"}</h3>
          <p>Paste a program entry into <code>src/catalog.json</code> to add it here.</p>
          <button class="add-program-button" onclick={() => openPanel("add")}>
            <Plus size={15} /> Add app
          </button>
        </section>
      {/if}
    </main>

    {#if selectedPrograms.length}
      <footer class="selection-dock">
        <div class="selection-summary">
          <strong>
            {selectedPrograms.length} {selectedCategory} selected
            <span class="summary-separator">•</span> {formatSize(selectedSize)} total
          </strong>
          <div class="selected-icons" aria-label="Selected programs">
            {#each selectedPrograms.slice(0, 4) as program (program.id)}
              <span style={`--logo-color: ${program.color}`} title={program.name}>
                {#if program.iconPath}
                  <img src={program.iconPath} alt="" />
                {:else}
                  {program.glyph}
                {/if}
              </span>
            {/each}
            {#if selectedPrograms.length > 4}
              <span class="more-selected">+{selectedPrograms.length - 4}</span>
            {/if}
          </div>
        </div>
        <div class="dock-run">
          <button class="run-button" disabled={!!busyId} onclick={() => void installSelected()}>
            <Zap size={17} fill="currentColor" /> RUN MULTI-INSTALL ({selectedPrograms.length})
          </button>
        </div>
        <div class="dock-actions">
          <button class="subtle-button" onclick={() => openPanel("settings")}><Folder size={14} /> Open Folder</button>
          <button class="subtle-button" onclick={() => (selectedIds = new Set())}><X size={14} /> Reset Selection</button>
        </div>
      </footer>
    {/if}
  </div>

  {#if activePanel}
    <div class="modal-backdrop" role="presentation" onclick={(event) => {
      if (event.target === event.currentTarget) activePanel = null;
    }}>
      <dialog open class="modal-card" aria-modal="true" aria-labelledby="panel-title">
        <header>
          <div class="modal-icon">
            {#if activePanel === "pc"}<MonitorCog size={20} />
            {:else if activePanel === "office"}<KeyRound size={20} />
            {:else if activePanel === "add"}<FileCode2 size={20} />
            {:else}<Settings size={20} />{/if}
          </div>
          <div><p class="eyebrow">PROGRAMS HUB v2.0</p><h2 id="panel-title">
            {activePanel === "pc"
              ? "PC specifications"
              : activePanel === "office"
                ? "Office tools"
                : activePanel === "add"
                  ? "Add an app"
                  : "Settings"}
          </h2></div>
          <button class="icon-action modal-close" aria-label="Close" onclick={() => (activePanel = null)}><X size={17} /></button>
        </header>
        <div class="modal-content">
          {#if activePanel === "pc"}
            <div class="panel-placeholder"><Cpu size={25} /><strong>Hardware overview</strong><span>Live CPU, memory, storage, motherboard, and GPU details will appear here.</span></div>
          {:else if activePanel === "office"}
            <div class="panel-placeholder"><KeyRound size={25} /><strong>Microsoft Office</strong><span>Install and manage supported Office editions from one place.</span></div>
          {:else if activePanel === "add"}
            <div class="add-guide">
              <p>Add your own apps by pasting one entry into <code>src/catalog.json</code>. Put an icon in <code>public/icons/</code>, then set its path and direct HTTPS download URL.</p>
              <pre>{programTemplate}</pre>
              <button class="subtle-button" onclick={() => void copyProgramTemplate()}>
                <Clipboard size={14} /> Copy app template
              </button>
            </div>
          {:else}
            <div class="panel-placeholder"><HardDrive size={25} /><strong>Downloads & preferences</strong><span>Choose where installers are saved and tune Programs Hub behavior.</span></div>
          {/if}
        </div>
        <footer><button class="subtle-button" onclick={() => (activePanel = null)}>Close</button></footer>
      </dialog>
    </div>
  {/if}

  {#if toast}
    <div class="toast" role="status"><CircleHelp size={17} />{toast}</div>
  {/if}
</div>
