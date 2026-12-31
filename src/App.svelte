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
    ShieldCheck,
    SlidersHorizontal,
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
  <div class="ambient ambient-one"></div>
  <div class="ambient ambient-two"></div>
  <div class="app-frame">
    <header class="topbar">
      <button class="brand" aria-label="Programs Hub home" onclick={() => setCategory("browsers")}>
        <span class="brand-mark"><img src="/app-icon.svg" alt="" /></span>
        <span class="brand-copy">
          <strong>PROGRAMS HUB</strong>
          <span>v2.0 <i>•</i> YOUR WINDOWS, READY</span>
        </span>
      </button>

      <div class="search-box">
        <Search size={19} />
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
        <div class="activation-pill"><ShieldCheck size={14} /> Activation: Active <ChevronDown size={13} /></div>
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
              {#if category.id === "browsers"}<Globe2 size={18} strokeWidth={1.8} />
              {:else if category.id === "software"}<AppWindow size={18} strokeWidth={1.8} />
              {:else if category.id === "utilities"}<Wrench size={18} strokeWidth={1.8} />
              {:else if category.id === "drivers"}<Cpu size={18} strokeWidth={1.8} />
              {:else}<SlidersHorizontal size={18} strokeWidth={1.8} />{/if}
            </span>
            <span class="category-label">{category.label}</span>
            <span class="category-count">{categoryCount(category.id).toString().padStart(2, "0")}</span>
            {#if activeCategory === category.id}<span class="tab-indicator"></span>{/if}
          </button>
        {/each}
      </nav>

      <div class="section-heading">
        <div>
          <h2>{searchQuery.trim() && searchScope === "all" ? "All programs" : categoryLabel(activeCategory)}</h2>
          <span>{filteredPrograms.length} {filteredPrograms.length === 1 ? "app" : "apps"}</span>
        </div>
        <button class="add-program-button" onclick={() => openPanel("add")}>
          <Plus size={15} /> Add app
        </button>
      </div>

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
          <button class="text-button" onclick={() => openPanel("add")}>Show app template</button>
        </section>
      {/if}
    </main>

    {#if selectedPrograms.length}
      <footer class="selection-dock">
        <div class="selection-summary">
          <span class="selection-count">{selectedPrograms.length}</span>
          <div><strong>{selectedPrograms.length} selected</strong><span>{formatSize(selectedSize)} total</span></div>
        </div>
        <div class="selected-icons" aria-label="Selected programs">
          {#each selectedPrograms.slice(0, 4) as program (program.id)}
            <span style={`--logo-color: ${program.color}`} title={program.name}>{program.glyph}</span>
          {/each}
          {#if selectedPrograms.length > 4}<span class="more-selected">+{selectedPrograms.length - 4}</span>{/if}
        </div>
        <div class="dock-actions">
          <button class="subtle-button" onclick={() => openPanel("settings")}><Folder size={14} /> Open Folder</button>
          <button class="subtle-button" onclick={() => (selectedIds = new Set())}><X size={14} /> Reset Selection</button>
          <button class="run-button" disabled={!!busyId} onclick={() => void installSelected()}>
            <Zap size={17} fill="currentColor" /> Run Multi-Install ({selectedPrograms.length})
          </button>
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
