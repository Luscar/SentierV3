using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sentier;

/// <summary>
/// Pages HTML autonomes : les détails d'une définition ou d'un arbre d'instances, avec leur diagramme Mermaid.
/// Seul Mermaid est chargé de l'extérieur ; le style et les outils du diagramme sont dans la page.
/// </summary>
internal static class PageHtml
{
    private const string CSS = """
        :root {
          --fond: #f4f6fb; --surface: #ffffff; --surface-2: #f8fafc; --bordure: #e3e8ef; --texte: #1b2430;
          --texte-doux: #5b6676; --accent: #4f46e5; --accent-2: #7c3aed; --accent-doux: #eef2ff;
          --vert: #15803d; --vert-doux: #dcfce7; --ambre: #b45309; --ambre-doux: #fef3c7;
          --rouge: #b91c1c; --rouge-doux: #fee2e2; --bleu: #1d4ed8; --bleu-doux: #dbeafe;
          --gris: #475569; --gris-doux: #e2e8f0; --ombre: 0 1px 2px rgba(16,24,40,.05), 0 4px 16px rgba(16,24,40,.06);
          --rayon: 14px; --mono: ui-monospace, "Cascadia Code", "SF Mono", Menlo, Consolas, monospace;
        }
        @media (prefers-color-scheme: dark) {
          :root {
            --fond: #0d1117; --surface: #161b22; --surface-2: #1c2230; --bordure: #2a3240; --texte: #e6edf3;
            --texte-doux: #9aa6b5; --accent: #818cf8; --accent-2: #a78bfa; --accent-doux: #23264a;
            --vert: #4ade80; --vert-doux: #11331f; --ambre: #fbbf24; --ambre-doux: #3a2a08;
            --rouge: #f87171; --rouge-doux: #3d1414; --bleu: #60a5fa; --bleu-doux: #13284a;
            --gris: #cbd5e1; --gris-doux: #283141; --ombre: 0 1px 2px rgba(0,0,0,.4), 0 6px 20px rgba(0,0,0,.35);
          }
        }
        * { box-sizing: border-box; }
        html { scroll-behavior: smooth; scroll-padding-top: 4.5rem; }
        body { margin: 0; font: 15px/1.55 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; color: var(--texte); background: var(--fond); }
        code { font-family: var(--mono); font-size: .85em; background: var(--surface-2); border: 1px solid var(--bordure); border-radius: 6px; padding: .05rem .35rem; white-space: pre-wrap; word-break: break-word; }
        .conteneur { max-width: 1280px; margin: 0 auto; padding: 0 1.5rem; }

        .entete { background: linear-gradient(120deg, #312e81 0%, #4f46e5 45%, #7c3aed 100%); color: #fff; padding: 2.2rem 0 2.4rem; position: relative; overflow: hidden; }
        .entete::after { content: ""; position: absolute; inset: auto -10% -60% auto; width: 520px; height: 520px; border-radius: 50%; background: radial-gradient(circle, rgba(255,255,255,.18), transparent 65%); }
        .surtitre { text-transform: uppercase; letter-spacing: .12em; font-size: .75rem; font-weight: 600; opacity: .8; }
        .entete h1 { margin: .35rem 0 .9rem; font-size: 2rem; line-height: 1.2; font-weight: 700; word-break: break-word; }
        .entete .puces { display: flex; flex-wrap: wrap; gap: .5rem; }
        .entete .puce { background: rgba(255,255,255,.16); border: 1px solid rgba(255,255,255,.25); color: #fff; }

        .sommaire { position: sticky; top: 0; z-index: 10; background: color-mix(in srgb, var(--surface) 85%, transparent); backdrop-filter: blur(10px); border-bottom: 1px solid var(--bordure); }
        .sommaire .conteneur { display: flex; gap: .25rem; overflow-x: auto; padding-top: .55rem; padding-bottom: .55rem; }
        .sommaire a { color: var(--texte-doux); text-decoration: none; font-size: .88rem; font-weight: 500; padding: .35rem .8rem; border-radius: 999px; white-space: nowrap; }
        .sommaire a:hover { background: var(--accent-doux); color: var(--accent); }

        main { margin-top: 1.5rem; padding-bottom: 3rem; }
        .carte { background: var(--surface); border: 1px solid var(--bordure); border-radius: var(--rayon); box-shadow: var(--ombre); margin-bottom: 1.5rem; overflow: hidden; }
        .carte-entete { display: flex; align-items: center; justify-content: space-between; gap: 1rem; flex-wrap: wrap; padding: 1rem 1.25rem; border-bottom: 1px solid var(--bordure); }
        .carte-entete h2 { margin: 0; font-size: 1.05rem; font-weight: 650; display: flex; align-items: center; gap: .6rem; }
        .carte-entete h2::before { content: ""; width: 4px; height: 1.1rem; border-radius: 2px; background: linear-gradient(var(--accent), var(--accent-2)); }
        .carte-corps { padding: 1.25rem; }
        .compte { color: var(--texte-doux); font-weight: 500; font-size: .85rem; }

        .resume { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 1px; background: var(--bordure); }
        .resume > div { background: var(--surface); padding: 1rem 1.25rem; }
        .resume dt { font-size: .72rem; text-transform: uppercase; letter-spacing: .08em; color: var(--texte-doux); font-weight: 600; margin-bottom: .3rem; }
        .resume dd { margin: 0; font-weight: 550; word-break: break-word; }

        .puce { display: inline-flex; align-items: center; gap: .35rem; font-size: .78rem; font-weight: 600; padding: .18rem .65rem; border-radius: 999px; background: var(--gris-doux); color: var(--gris); white-space: nowrap; }
        .puce.point::before { content: ""; width: .45rem; height: .45rem; border-radius: 50%; background: currentColor; }
        .s-en_cours { background: var(--bleu-doux); color: var(--bleu); }
        .s-terminee { background: var(--vert-doux); color: var(--vert); }
        .s-annulee { background: var(--rouge-doux); color: var(--rouge); }
        .t-systeme { background: var(--bleu-doux); color: var(--bleu); }
        .t-decision { background: var(--ambre-doux); color: var(--ambre); }
        .t-interactif { background: var(--accent-doux); color: var(--accent); }
        .t-signal { background: #fce7f3; color: #be185d; }
        .t-temps { background: #cffafe; color: #0e7490; }
        .t-sous { background: #ede9fe; color: #6d28d9; }
        .t-fin { background: var(--gris-doux); color: var(--gris); }
        @media (prefers-color-scheme: dark) {
          .t-signal { background: #3b1027; color: #f9a8d4; } .t-temps { background: #0c3340; color: #67e8f9; } .t-sous { background: #2b1d55; color: #c4b5fd; }
        }

        .outils { display: flex; gap: .4rem; flex-wrap: wrap; }
        .outils button { font: inherit; font-size: .82rem; font-weight: 550; color: var(--texte); background: var(--surface-2); border: 1px solid var(--bordure); border-radius: 8px; padding: .3rem .7rem; cursor: pointer; transition: background .15s, border-color .15s; }
        .outils button:hover { border-color: var(--accent); color: var(--accent); }
        .legende { display: flex; gap: 1rem; flex-wrap: wrap; padding: .75rem 1.25rem 0; font-size: .82rem; color: var(--texte-doux); }
        .legende span { display: inline-flex; align-items: center; gap: .4rem; }
        .legende i { width: .9rem; height: .9rem; border-radius: 4px; border: 2px solid; display: inline-block; }
        .zone-diagramme { overflow: auto; padding: 1.25rem; max-height: 78vh; background-image: radial-gradient(var(--bordure) 1px, transparent 1px); background-size: 18px 18px; }
        .zone-diagramme:fullscreen { background-color: var(--surface); max-height: none; }
        pre.mermaid { margin: 0; background: transparent; font-family: var(--mono); font-size: .8rem; color: var(--texte-doux); }
        pre.mermaid svg { max-width: none; height: auto; }
        pre.mermaid svg .cliquable { cursor: pointer; }
        pre.mermaid svg .cluster-label.cliquable:hover { text-decoration: underline; }
        pre.mermaid svg .cliquable:hover :is(rect, polygon, path, circle) { stroke: var(--accent) !important; stroke-width: 2.5px !important; }
        .outils button[aria-pressed="true"] { background: var(--accent-doux); border-color: var(--accent); color: var(--accent); }
        a.lien { text-decoration: none; }
        a.lien code { color: var(--accent); border-color: color-mix(in srgb, var(--accent) 35%, var(--bordure)); }
        a.lien:hover code { background: var(--accent-doux); }

        .defile { overflow-x: auto; }
        table { border-collapse: separate; border-spacing: 0; width: 100%; font-size: .9rem; }
        th { position: sticky; top: 0; background: var(--surface-2); color: var(--texte-doux); font-size: .72rem; text-transform: uppercase; letter-spacing: .07em; font-weight: 650; text-align: left; padding: .65rem 1rem; border-bottom: 1px solid var(--bordure); white-space: nowrap; }
        td { padding: .6rem 1rem; border-bottom: 1px solid var(--bordure); vertical-align: top; }
        tr:last-child td { border-bottom: 0; }
        tbody tr:hover td { background: var(--surface-2); }
        tr.courant td { background: var(--ambre-doux); }
        tr.courant td:first-child { box-shadow: inset 4px 0 0 var(--ambre); }
        .sorties { display: flex; flex-direction: column; gap: .25rem; }
        .fleche { color: var(--texte-doux); }
        .vide { color: var(--texte-doux); font-style: italic; margin: 0; padding: 1.25rem; }

        .arbre { display: flex; flex-direction: column; gap: .75rem; padding: 1.25rem; }
        .noeud-arbre { border: 1px solid var(--bordure); border-radius: 12px; padding: .9rem 1.1rem; background: var(--surface-2); position: relative; }
        .noeud-arbre.actif { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-doux); }
        .noeud-arbre.enfant::before { content: ""; position: absolute; left: -1.1rem; top: -0.8rem; width: .9rem; height: 2.2rem; border-left: 2px solid var(--bordure); border-bottom: 2px solid var(--bordure); border-bottom-left-radius: 8px; }
        .noeud-arbre header { display: flex; align-items: center; gap: .6rem; flex-wrap: wrap; margin-bottom: .6rem; }
        .noeud-arbre header strong { font-size: 1rem; }
        .noeud-arbre header .id { color: var(--texte-doux); font-size: .85rem; }
        .champs { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: .5rem 1.25rem; margin: 0; }
        .champs dt { font-size: .7rem; text-transform: uppercase; letter-spacing: .07em; color: var(--texte-doux); font-weight: 600; }
        .champs dd { margin: 0; font-size: .9rem; }

        .chronologie { list-style: none; margin: 0; padding: 1.25rem 1.25rem 1.25rem 2.4rem; position: relative; }
        .chronologie::before { content: ""; position: absolute; left: 1.45rem; top: 1.6rem; bottom: 1.6rem; width: 2px; background: var(--bordure); }
        .chronologie li { position: relative; display: grid; grid-template-columns: 9.5rem 1fr; gap: .2rem 1rem; padding: .45rem 0 .45rem .9rem; }
        .chronologie li::before { content: ""; position: absolute; left: -1.25rem; top: .85rem; width: .7rem; height: .7rem; border-radius: 50%; background: var(--surface); border: 2px solid var(--gris); }
        .chronologie li.e-entree::before { border-color: var(--bleu); background: var(--bleu-doux); }
        .chronologie li.e-sortie::before { border-color: var(--vert); background: var(--vert-doux); }
        .chronologie li.e-annulation::before { border-color: var(--rouge); background: var(--rouge-doux); }
        .chronologie time { color: var(--texte-doux); font-size: .85rem; font-variant-numeric: tabular-nums; padding-top: .1rem; }
        .chronologie .quoi { display: flex; align-items: center; gap: .5rem; flex-wrap: wrap; }
        .chronologie .meta { grid-column: 2; color: var(--texte-doux); font-size: .8rem; }
        .e-entree .puce { background: var(--bleu-doux); color: var(--bleu); }
        .e-sortie .puce { background: var(--vert-doux); color: var(--vert); }
        .e-annulation .puce { background: var(--rouge-doux); color: var(--rouge); }

        footer { text-align: center; color: var(--texte-doux); font-size: .8rem; padding: 0 0 2rem; }
        .toast { position: fixed; bottom: 1.5rem; left: 50%; transform: translate(-50%, 1rem); opacity: 0; background: var(--texte); color: var(--surface); padding: .55rem 1rem; border-radius: 10px; font-size: .88rem; transition: all .2s; pointer-events: none; }
        .toast.visible { opacity: 1; transform: translate(-50%, 0); }
        @media (max-width: 640px) { .entete h1 { font-size: 1.5rem; } .chronologie li { grid-template-columns: 1fr; } .chronologie .meta { grid-column: 1; } }
        @media print {
          body { background: #fff; } .sommaire, .outils, .toast { display: none; } .entete { padding: 1rem 0; color: #000; background: none; }
          .entete .puce { color: #000; border-color: #999; } main { margin-top: 0; } .carte { box-shadow: none; break-inside: avoid; }
          .zone-diagramme { max-height: none; background: none; }
        }
        """;

    private const string SCRIPT = """
        const sombre = matchMedia("(prefers-color-scheme: dark)").matches;
        mermaid.initialize({
          startOnLoad: false, securityLevel: "strict", theme: sombre ? "dark" : "base",
          flowchart: { useMaxWidth: false, curve: "step", padding: 14, nodeSpacing: 45, rankSpacing: 55 },
          themeVariables: sombre ? { fontFamily: "system-ui, sans-serif" } : {
            fontFamily: "system-ui, sans-serif", primaryColor: "#eef2ff", primaryBorderColor: "#6366f1",
            primaryTextColor: "#1b2430", lineColor: "#64748b", secondaryColor: "#f5f3ff", tertiaryColor: "#f8fafc",
            clusterBkg: "#f8fafc", clusterBorder: "#c7d2fe", edgeLabelBackground: "#ffffff",
          },
        });
        const bloc = document.querySelector("pre.mermaid");
        const zone = document.querySelector(".zone-diagramme");
        const sources = { plie: bloc.textContent, deplie: bloc.dataset.deplie };
        const liens = JSON.parse(bloc.dataset.liens || "{}");
        let source = sources.plie, svg = null, largeur = 0, zoom = 1, rendus = 0;
        const appliquer = () => {
          if (!svg) return;
          svg.style.width = `${largeur * zoom}px`;
          document.querySelector("[data-zoom='0']").textContent = `${Math.round(zoom * 100)} %`;
        };
        // Un sous-processus (nœud, ou titre de son cadre une fois déplié) ouvre la page de sa définition.
        const relier = () => {
          for (const [id, url] of Object.entries(liens)) {
            const cadre = svg.querySelector(`g.cluster[data-id="${id}"], g.cluster[id="${id}"], g.cluster[id$="-${id}"]`);
            const cible = svg.querySelector(`g.node[data-id="${id}"]`)
              ?? [...svg.querySelectorAll("g.node")].find(g => g.id.match(/flowchart-(.+)-\d+$/)?.[1] === id)
              ?? cadre?.querySelector(".cluster-label") ?? cadre;
            if (!cible) continue;
            cible.classList.add("cliquable");
            cible.setAttribute("role", "link");
            const titre = document.createElementNS("http://www.w3.org/2000/svg", "title");
            titre.textContent = "Ouvrir la définition";
            cible.prepend(titre);
            cible.addEventListener("click", e => { e.stopPropagation(); location.href = url; });
          }
        };
        // Flèches à angles droits ou à 45° : la courbe « step » de Mermaid donne des coins droits, chacun est
        // coupé d'un biseau à 45° aussi grand que les segments voisins le permettent, puis tout coin est arrondi.
        const RAYON = 6, DEPART = 6, ARRIVEE = 14;
        const longueur = (a, b) => Math.hypot(b.x - a.x, b.y - a.y);
        // Sans points confondus ni alignés : chaque point restant est un coin.
        const nettoyer = points => {
          const p = [];
          for (const q of points) {
            const a = p.at(-1), b = p.at(-2);
            if (a && longueur(a, q) < .5) continue;
            if (a && b && Math.abs((a.x - b.x) * (q.y - b.y) - (a.y - b.y) * (q.x - b.x)) < .5 * longueur(b, q)) p.pop();
            p.push(q);
          }
          return p;
        };
        const biseauter = p => {
          const q = [p[0]], dernier = p.length - 2;
          for (let i = 1; i < p.length - 1; i++) {
            const [a, c, b] = [p[i - 1], p[i], p[i + 1]];
            const l1 = longueur(a, c), l2 = longueur(c, b);
            const u = { x: (c.x - a.x) / l1, y: (c.y - a.y) / l1 }, w = { x: (b.x - c.x) / l2, y: (b.y - c.y) / l2 };
            // Un segment entre deux coins se partage ; près des nœuds, un bout reste droit pour la pointe.
            const d = Math.min(i === 1 ? l1 - DEPART : l1 / 2, i === dernier ? l2 - ARRIVEE : l2 / 2);
            if (Math.abs(u.x * w.x + u.y * w.y) > .01 || d < 1) { q.push(c); continue; }
            q.push({ x: c.x - u.x * d, y: c.y - u.y * d }, { x: c.x + w.x * d, y: c.y + w.y * d });
          }
          q.push(p.at(-1));
          return nettoyer(q);
        };
        const arrondir = () => {
          for (const chemin of svg.querySelectorAll("path.flowchart-link, .edgePaths path")) {
            const n = (chemin.getAttribute("d") ?? "").match(/-?\d*\.?\d+(?:e-?\d+)?/gi)?.map(Number) ?? [];
            if (n.length < 6 || /[CQSAZ]/i.test(chemin.getAttribute("d"))) continue;
            const points = [];
            for (let i = 0; i + 1 < n.length; i += 2) points.push({ x: n[i], y: n[i + 1] });
            let p = nettoyer(points);
            if (p.length < 3) continue;
            p = biseauter(p);
            let d = `M${p[0].x},${p[0].y}`;
            for (let i = 1; i < p.length - 1; i++) {
              const [a, c, b] = [p[i - 1], p[i], p[i + 1]];
              const l1 = longueur(a, c), l2 = longueur(c, b), r = Math.min(RAYON, l1 / 2, l2 / 2);
              d += `L${c.x + (a.x - c.x) * r / l1},${c.y + (a.y - c.y) * r / l1}`
                + `Q${c.x},${c.y} ${c.x + (b.x - c.x) * r / l2},${c.y + (b.y - c.y) * r / l2}`;
            }
            chemin.setAttribute("d", d + `L${p.at(-1).x},${p.at(-1).y}`);
          }
        };
        // Un grand diagramme est d'abord ajusté à la largeur ; « 100 % » le remet en taille réelle.
        const dessiner = async texte => {
          source = texte;
          const { svg: rendu } = await mermaid.render(`diagramme-${++rendus}`, texte);
          bloc.innerHTML = rendu;
          svg = bloc.querySelector("svg");
          largeur = svg ? (svg.viewBox.baseVal?.width || svg.getBoundingClientRect().width) : 0;
          zoom = largeur && largeur > zone.clientWidth - 40 ? Math.max(.2, (zone.clientWidth - 40) / largeur) : 1;
          if (svg) { arrondir(); relier(); }
          appliquer();
        };
        await dessiner(sources.plie);
        document.querySelector("[data-deplier]")?.addEventListener("click", async e => {
          const deplie = e.currentTarget.getAttribute("aria-pressed") !== "true";
          e.currentTarget.setAttribute("aria-pressed", deplie);
          e.currentTarget.textContent = deplie ? "Replier les sous-processus" : "Déplier les sous-processus";
          await dessiner(deplie ? sources.deplie : sources.plie);
        });
        const toast = document.querySelector(".toast");
        const annoncer = texte => { toast.textContent = texte; toast.classList.add("visible"); setTimeout(() => toast.classList.remove("visible"), 1600); };
        document.querySelectorAll("[data-zoom]").forEach(b => b.addEventListener("click", () => {
          const pas = b.dataset.zoom;
          zoom = pas === "0" ? 1 : Math.min(4, Math.max(.2, zoom * (pas === "+" ? 1.25 : .8)));
          appliquer();
        }));
        document.querySelector("[data-ajuster]")?.addEventListener("click", () => {
          if (largeur) { zoom = Math.min(4, (zone.clientWidth - 40) / largeur); appliquer(); }
        });
        document.querySelector("[data-plein-ecran]")?.addEventListener("click", () => zone.requestFullscreen?.());
        document.querySelector("[data-copier]")?.addEventListener("click", async () => {
          try { await navigator.clipboard.writeText(source.trim() + "\n"); annoncer("Code Mermaid copié"); }
          catch { annoncer("Copie impossible dans ce navigateur"); }
        });
        """;

    /// <param name="trouver">Définition d'une clé, pour déplier les sous-processus ; null si inconnue.</param>
    /// <param name="appelants">Clés des définitions qui appellent celle-ci en sous-processus.</param>
    /// <param name="lien">Adresse de la page d'une définition, ou null pour ne pas faire de lien.</param>
    public static string Definition(DefinitionProcessus definition, Func<string, DefinitionProcessus?> trouver,
        IReadOnlyList<string> appelants, Func<string, string?> lien, string urlMermaid)
    {
        var noeuds = definition.ListeNoeuds;
        var types = noeuds.Select(n => Decrire(n)).GroupBy(d => (d.Type, d.Classe)).Select(g => Puce($"{g.Count()} × {g.Key.Type}", g.Key.Classe));
        var sousProcessus = noeuds.OfType<NoeudSousProcessus>().Select(n => n.CleDefinition).Distinct().ToArray();

        var corps = new StringBuilder();
        Entete(corps, "Définition de processus", definition.Cle,
            [Puce($"{noeuds.Count} nœuds", null), .. types]);
        Sommaire(corps, [("diagramme", "Diagramme"), ("noeuds", "Nœuds"), ("correspondances", "Correspondances")]);
        corps.Append("<main class=\"conteneur\">\n");

        Resume(corps,
        [
            ("Clé", Code(definition.Cle)),
            ("Départ", Code(definition.Debut)),
            ("Fins", string.Join(" ", noeuds.OfType<NoeudFin>().Select(f => Code(f.NomFin)))),
            ("Sous-processus appelés", Cles(sousProcessus, lien)),
            ("Appelé par", Cles(appelants, lien)),
        ]);

        var cibles = new Dictionary<string, string>(StringComparer.Ordinal);
        var plie = DiagrammeMermaid.Definition(definition, OrientationDiagramme.Horizontale, null, cibles);
        var deplie = sousProcessus.Length == 0 ? null
            : DiagrammeMermaid.Definition(definition, OrientationDiagramme.Horizontale, trouver, cibles);
        var liens = cibles.Select(c => (c.Key, Url: lien(c.Value))).Where(c => c.Url is not null).ToDictionary(c => c.Key, c => c.Url!);
        Diagramme(corps, plie, legende: false, deplie, liens);
        Noeuds(corps, definition, null, lien);

        Carte(corps, "correspondances", "Correspondances", definition.Correspondances.Count,
            c => Table(c, ["Ancien nœud", "Nouveau nœud"],
                definition.Correspondances.Select(x => new[] { Code(x.Key), Code(x.Value) }), "Aucune correspondance."));
        return Page($"Définition {definition.Cle}", corps, urlMermaid);
    }

    public static string Instance(IReadOnlyList<(InstanceProcessus Instance, DefinitionProcessus Definition, string? Courant)> arbre,
        string diagramme, IReadOnlyList<EvenementHistorique> historique, string urlMermaid)
    {
        var tete = arbre[0].Instance;
        var active = arbre[^1];
        var corps = new StringBuilder();
        Entete(corps, "Instance de processus", tete.CleCorrelation,
        [
            Statut(tete),
            Puce($"Définition {tete.CleDefinition}", null),
            Puce($"{arbre.Count} instance{(arbre.Count > 1 ? "s" : "")} dans l'arbre", null),
        ]);
        Sommaire(corps, [("diagramme", "Diagramme"), ("arbre", "Arbre d'instances"), ("variables", "Variables"), ("noeuds", "Nœuds"), ("historique", "Historique")]);
        corps.Append("<main class=\"conteneur\">\n");

        Resume(corps,
        [
            ("Clé de corrélation", Code(tete.CleCorrelation)),
            ("Identifiant d'affaires", E(tete.IdAffaire.ToString(CultureInfo.InvariantCulture))),
            ("Statut", Statut(tete)),
            ("Nœud actif", $"{Code(active.Courant ?? active.Instance.NoeudCourant)} <span class=\"compte\">dans {E(active.Definition.Cle)}</span>"),
            ("Démarrée", $"{E(Date(tete.DateDemarrage))} <span class=\"compte\">par {E(tete.ActeurDemarrage)}</span>"),
            ("Terminée", tete.DateFin is null ? "<span class=\"compte\">—</span>" : $"{E(Date(tete.DateFin))}{(tete.NomFin is null ? "" : $" {Code(tete.NomFin)}")}"),
        ]);
        Diagramme(corps, diagramme, legende: true);

        Carte(corps, "arbre", "Arbre d'instances", arbre.Count, c =>
        {
            c.Append("<div class=\"arbre\">\n");
            for (var i = 0; i < arbre.Count; i++)
            {
                var (instance, definition, courant) = arbre[i];
                var classes = "noeud-arbre" + (i > 0 ? " enfant" : "") + (i == arbre.Count - 1 && instance.EnCours ? " actif" : "");
                c.Append($"<article class=\"{classes}\" style=\"margin-left:{i * 1.75:0.##}rem\">\n<header><strong>{E(definition.Cle)}</strong>")
                    .Append($"<span class=\"id\">instance {instance.IdInstance}</span>{Statut(instance)}</header>\n");
                Champs(c,
                [
                    ("Nœud courant", Code(courant ?? instance.NoeudCourant)),
                    ("Attente", E(instance.TypeAttente?.Libelle)),
                    ("Tâche", E(instance.RefTache?.ToString(CultureInfo.InvariantCulture))),
                    ("Échéance", E(Date(instance.DateEcheance))),
                    ("Groupe de signal", Code(instance.GroupeSignal)),
                ]);
                c.Append("</article>\n");
            }
            c.Append("</div>\n");
        });

        var variables = active.Instance.Variables.EnTexte().ToArray();
        Carte(corps, "variables", $"Variables de l'instance {active.Instance.IdInstance}", variables.Length,
            c => Table(c, ["Variable", "Valeur"], variables.Select(v => new[] { Code(v.Nom), Code(v.Json) }), "Aucune variable."));

        Noeuds(corps, active.Definition, active.Courant);

        Carte(corps, "historique", "Historique", historique.Count, c =>
        {
            if (historique.Count == 0)
            {
                c.Append("<p class=\"vide\">Aucun événement : l'historique n'était pas actif ou n'a pas été fourni.</p>\n");
                return;
            }
            c.Append("<ol class=\"chronologie\">\n");
            foreach (var e in historique)
            {
                c.Append($"<li class=\"e-{E(e.Evenement.ToLowerInvariant())}\"><time>{E(Date(e.Date))}</time>")
                    .Append($"<div class=\"quoi\">{Code(e.Noeud)}<span class=\"puce\">{E(e.Evenement)}</span>")
                    .Append(e.Transition is null ? "" : $"<span class=\"fleche\">→</span>{Code(e.Transition)}")
                    .Append($"</div><div class=\"meta\">{E(e.CleDefinition)} · instance {e.IdInstance}{(e.Acteur is null ? "" : $" · {E(e.Acteur)}")}</div></li>\n");
            }
            c.Append("</ol>\n");
        });
        return Page($"Instance {tete.CleCorrelation}", corps, urlMermaid);
    }

    private static void Noeuds(StringBuilder corps, DefinitionProcessus definition, string? courant, Func<string, string?>? lien = null)
        => Carte(corps, "noeuds", $"Nœuds de {definition.Cle}", definition.ListeNoeuds.Count, c => Table(c, ["Nœud", "Type", "Détail", "Sorties"],
            definition.ListeNoeuds.Select(n =>
            {
                var (type, classe, detail) = Decrire(n);
                var sorties = string.Join("", DiagrammeMermaid.Sorties(n)
                    .Select(s => "<span>" + (s.Libelle is null ? "" : $"{E(s.Libelle)} <span class=\"fleche\">→</span> ") + Code(s.Cible) + "</span>"));
                var texte = n is NoeudSousProcessus appel && lien?.Invoke(appel.CleDefinition) is { } url
                    ? $"Définition {Lien(url, appel.CleDefinition)}" : E(detail);
                return new[] { Code(n.Id), Puce(type, classe), texte, $"<div class=\"sorties\">{sorties}</div>" };
            }),
            "Aucun nœud.",
            definition.ListeNoeuds.Select(n => n.Id == courant)));

    private static (string Type, string Classe, string? Detail) Decrire(Noeud noeud) => noeud switch
    {
        NoeudSysteme n => ("Systémique", "t-systeme", $"Commande {n.Commande.Type.Name}"),
        NoeudDecision n => ("Décision", "t-decision", n.Requete is { } requete ? $"Requête {requete.Type.Name}" : "Sur une variable"),
        NoeudInteractif n => ("Interactif", "t-interactif", string.Join(" ; ", new[]
        {
            $"Tâche {n.CodeTache}",
            n.Avant is null ? null : $"avant : {n.Avant.Type.Name}",
            n.Apres is null ? null : $"après : {n.Apres.Type.Name}",
        }.OfType<string>())),
        NoeudAttenteSignal n => ("Attente de signal", "t-signal", n.Groupe is null ? null : "Abonnée à un groupe de corrélation"),
        NoeudAttenteTemps n => ("Attente de temps", "t-temps", n.Duree is { } duree ? DiagrammeMermaid.Duree(duree)
            : n.Requete is { } requete ? $"Date de la requête {requete.Type.Name}" : $"Date de la variable {n.Date}"),
        NoeudSousProcessus n => ("Sous-processus", "t-sous", $"Définition {n.CleDefinition}"),
        NoeudFin n => ("Fin", "t-fin", $"Nom de fin : {n.NomFin}"),
        _ => (noeud.GetType().Name, "", null),
    };

    private static void Entete(StringBuilder corps, string surtitre, string titre, IEnumerable<string> puces)
        => corps.Append($"<header class=\"entete\"><div class=\"conteneur\">\n<div class=\"surtitre\">Sentier · {E(surtitre)}</div>\n")
            .Append($"<h1>{E(titre)}</h1>\n<div class=\"puces\">").AppendJoin("", puces).Append("</div>\n</div></header>\n");

    private static void Sommaire(StringBuilder corps, (string Ancre, string Titre)[] liens)
        => corps.Append("<nav class=\"sommaire\"><div class=\"conteneur\">")
            .AppendJoin("", liens.Select(l => $"<a href=\"#{l.Ancre}\">{E(l.Titre)}</a>")).Append("</div></nav>\n");

    private static void Resume(StringBuilder corps, (string Titre, string Valeur)[] champs)
        => corps.Append("<section class=\"carte\"><dl class=\"resume\">")
            .AppendJoin("", champs.Select(c => $"<div><dt>{E(c.Titre)}</dt><dd>{c.Valeur}</dd></div>")).Append("</dl></section>\n");

    private static void Champs(StringBuilder corps, (string Titre, string Valeur)[] champs)
        => corps.Append("<dl class=\"champs\">")
            .AppendJoin("", champs.Where(c => c.Valeur.Length > 0).Select(c => $"<div><dt>{E(c.Titre)}</dt><dd>{c.Valeur}</dd></div>"))
            .Append("</dl>\n");

    private static void Carte(StringBuilder corps, string ancre, string titre, int? compte, Action<StringBuilder> contenu)
    {
        corps.Append($"<section class=\"carte\" id=\"{ancre}\">\n<div class=\"carte-entete\"><h2>{E(titre)}")
            .Append(compte is { } n ? $" <span class=\"compte\">{n}</span>" : "").Append("</h2></div>\n");
        contenu(corps);
        corps.Append("</section>\n");
    }

    /// <param name="deplie">Le même diagramme, sous-processus dépliés ; null s'il n'y en a pas.</param>
    /// <param name="liens">Identifiant Mermaid d'un sous-processus → adresse de la page de sa définition.</param>
    private static void Diagramme(StringBuilder corps, string mermaid, bool legende, string? deplie = null,
        IReadOnlyDictionary<string, string>? liens = null)
    {
        corps.Append("<section class=\"carte\" id=\"diagramme\">\n<div class=\"carte-entete\"><h2>Diagramme</h2><div class=\"outils\">")
            .Append("<button type=\"button\" data-zoom=\"-\" title=\"Réduire\">−</button>")
            .Append("<button type=\"button\" data-zoom=\"0\" title=\"Taille réelle\">100 %</button>")
            .Append("<button type=\"button\" data-zoom=\"+\" title=\"Agrandir\">+</button>")
            .Append("<button type=\"button\" data-ajuster>Ajuster</button>")
            .Append(deplie is null ? "" : "<button type=\"button\" data-deplier aria-pressed=\"false\">Déplier les sous-processus</button>")
            .Append("<button type=\"button\" data-plein-ecran>Plein écran</button>")
            .Append("<button type=\"button\" data-copier>Copier le Mermaid</button>")
            .Append("</div></div>\n");
        if (legende)
            corps.Append("<div class=\"legende\"><span><i style=\"border:4px solid #e37400\"></i>Nœud courant</span>")
                .Append("<span><i style=\"border:3px solid #15803d\"></i>Nœud déjà traversé</span>")
                .Append("<span>Remplissage : couleur du type de nœud</span></div>\n");
        corps.Append("<div class=\"zone-diagramme\"><pre class=\"mermaid\"")
            .Append(deplie is null ? "" : $" data-deplie=\"{E(deplie)}\"")
            .Append(liens is null || liens.Count == 0 ? "" : $" data-liens=\"{E(JsonSerializer.Serialize(liens))}\"")
            .Append(">\n").Append(E(mermaid)).Append("</pre></div>\n</section>\n");
    }

    private static void Table(StringBuilder corps, string[] entetes, IEnumerable<string[]> lignes, string vide, IEnumerable<bool>? enEvidence = null)
    {
        var liste = lignes.ToArray();
        if (liste.Length == 0)
        {
            corps.Append($"<p class=\"vide\">{E(vide)}</p>\n");
            return;
        }
        var evidence = enEvidence?.ToArray();
        corps.Append("<div class=\"defile\"><table>\n<thead><tr>").AppendJoin("", entetes.Select(e => $"<th>{E(e)}</th>")).Append("</tr></thead>\n<tbody>\n");
        for (var i = 0; i < liste.Length; i++)
            corps.Append(evidence?[i] == true ? "<tr class=\"courant\">" : "<tr>")
                .AppendJoin("", liste[i].Select(c => $"<td>{c}</td>")).Append("</tr>\n");
        corps.Append("</tbody></table></div>\n");
    }

    private static string Page(string titre, StringBuilder corps, string urlMermaid) => $$"""
        <!doctype html>
        <html lang="fr">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="color-scheme" content="light dark">
        <title>{{E(titre)}}</title>
        <style>
        {{CSS}}
        </style>
        </head>
        <body>
        {{corps}}</main>
        <footer>Généré par Sentier</footer>
        <div class="toast" role="status" aria-live="polite"></div>
        <script type="module">
        import mermaid from "{{E(urlMermaid)}}";
        {{SCRIPT}}
        </script>
        </body>
        </html>

        """;

    private static string Statut(InstanceProcessus instance)
        => Puce(instance.Statut.Libelle, $"point s-{instance.Statut.Code.ToLowerInvariant()}");

    private static string Puce(string texte, string? classe) => $"<span class=\"puce{(classe is null ? "" : " " + classe)}\">{E(texte)}</span>";

    private static string? Date(DateTime? date) => date?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Des clés de définition, chacune liée à sa page si elle en a une.</summary>
    private static string Cles(IReadOnlyCollection<string> cles, Func<string, string?> lien)
        => cles.Count == 0 ? "<span class=\"compte\">Aucun</span>"
            : string.Join(" ", cles.Select(c => lien(c) is { } url ? Lien(url, c) : Code(c)));

    private static string Lien(string url, string cle) => $"<a class=\"lien\" href=\"{E(url)}\">{Code(cle)}</a>";

    private static string Code(string? texte) => string.IsNullOrEmpty(texte) ? "" : $"<code>{E(texte)}</code>";

    /// <summary>Échappe le texte pour le HTML ; la page est en UTF-8, les accents restent tels quels.</summary>
    private static string E(string? texte) => (texte ?? "")
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
}
