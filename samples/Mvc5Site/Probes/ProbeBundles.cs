using System;
using System.Collections.Generic;
using System.Configuration;
using System.Web.Optimization;
using DragonBundles;

namespace Mvc5Site
{
    /// <summary>
    /// Plain System.Web bundles (no transforms) that pin what System.Web.Optimization does where nothing else says
    /// (#149, ADR 0018): the order a folder's files come in (a <c>*</c> pattern, <c>IncludeDirectory</c>), with the
    /// default orderer, with an identity orderer and with <c>FileSetOrderList</c> cleared, and what it does with an
    /// <c>Include</c> of a file that does not exist. The files in Probes/order are named so that an ordinal, an ordinal
    /// case-insensitive and a culture-sensitive sort put them in different orders. Not rendered on the page;
    /// FolderOrderTests and FileSetsClearedTests read them through <c>ResolvedFiles</c>. Kept out of Content/ and
    /// Scripts/, which samples/CoreSite mirrors.
    /// </summary>
    public static class ProbeBundles
    {
        /// <summary>What registering each probe threw, by bundle path; absent when it threw nothing.</summary>
        public static Dictionary<string, string> Thrown { get; } = new Dictionary<string, string>();

        public static void Register(BundleCollection bundles)
        {
            // A Web.config switch, so a throwaway copy of the site can probe a BundleConfig that clears the file sets.
            if (ConfigurationManager.AppSettings["probes:clearFileSets"] == "true")
            {
                bundles.FileSetOrderList.Clear();
            }

            Add(bundles, "~/probes/wildcard", b => b.Include("~/Probes/order/*.js"));
            Add(bundles, "~/probes/directory", b => b.IncludeDirectory("~/Probes/order", "*.js"));
            Add(bundles, "~/probes/directory-deep", b => b.IncludeDirectory("~/Probes/order", "*.js", true));
            Add(bundles, "~/probes/listed-directory", b =>
            {
                b.Orderer = new AsListedOrderer();
                return b.IncludeDirectory("~/Probes/order", "*.js");
            });
            Add(bundles, "~/probes/missing", b => b.Include("~/Probes/order/ab.js", "~/Probes/missing.js"));
            Add(bundles, "~/probes/missing-version", b => b.Include("~/Probes/none-{version}.js"));

            // #106, ADR 0019: Probes/deep has sibling subfolders whose names sort differently by ordinal, ordinal
            // case-insensitive and culture comparison, and a subfolder of its own, so the order IncludeDirectory serves
            // them in shows. DragonBundles' "folder/**/*.js" registrations stand for that IncludeDirectory, and must
            // serve the same files in the same order.
            Add(bundles, "~/probes/deep", b => b.IncludeDirectory("~/Probes/deep", "*.js", true));
            Try("~/probes/deep-js", () => bundles.AddScriptBundle("~/probes/deep-js", "~/Probes/deep/**/*.js"));
            Try("~/probes/deep-css", () => bundles.AddStyleBundle("~/probes/deep-css", "~/Probes/deep/**/*.css"));
        }

        static void Try(string path, Action register)
        {
            try
            {
                register();
            }
            catch (Exception ex)
            {
                Thrown[path] = ex.GetType().Name + ": " + ex.Message;
            }
        }

        static void Add(BundleCollection bundles, string path, Func<Bundle, Bundle> include)
        {
            try
            {
                // A plain Bundle: which files are served, and in what order, is the collection's and the orderer's
                // business, the same for a ScriptBundle. A ScriptBundle would also minify with WebGrease, which this
                // sample doesn't load (its own bundles use NUglify).
                bundles.Add(include(new Bundle(path)));
            }
            catch (Exception ex)
            {
                Thrown[path] = ex.GetType().Name + ": " + ex.Message;
            }
        }

        /// <summary>An identity orderer, as a BundleConfig's own <c>IBundleOrderer</c> that returns its files.</summary>
        sealed class AsListedOrderer : IBundleOrderer
        {
            public IEnumerable<BundleFile> OrderFiles(BundleContext context, IEnumerable<BundleFile> files) => files;
        }
    }
}
