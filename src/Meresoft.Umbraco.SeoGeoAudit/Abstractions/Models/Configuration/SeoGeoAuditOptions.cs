namespace Meresoft.Umbraco.SeoGeoAudit.Abstractions.Models.Configuration;

/// <summary>Configuration for SEO and GEO audits.</summary>
public sealed class SeoGeoAuditOptions
{
    /// <summary>Whether auditing is enabled.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Automatic audit schedule.</summary>
    public ScheduleOptions Schedule { get; set; } = new();

    /// <summary>Execution limits.</summary>
    public EngineOptions Engine { get; set; } = new();

    /// <summary>Content selection rules.</summary>
    public ScopeOptions Scope { get; set; } = new();

    /// <summary>Retention and rollback periods.</summary>
    public StorageOptions Storage { get; set; } = new();

    /// <summary>External service settings.</summary>
    public IntegrationsOptions Integrations { get; set; } = new();

    /// <summary>Thresholds used by audit checks.</summary>
    public ThresholdsOptions Thresholds { get; set; } = new();

    /// <summary>Automatic audit schedule.</summary>
    public sealed class ScheduleOptions
    {
        /// <summary>Cron expression for scheduled runs.</summary>
        public string Cron { get; set; } = "0 3 * * *";

        /// <summary>Whether scheduled runs are enabled.</summary>
        public bool Enabled { get; set; } = true;
    }

    /// <summary>Default execution limits.</summary>
    public sealed class EngineOptions
    {
        /// <summary>Maximum number of concurrent operations.</summary>
        public int MaxDegreeOfParallelism { get; set; } = 4;

        /// <summary>Time limit for a run in minutes.</summary>
        public int AuditTimeoutMinutes { get; set; } = 60;

        /// <summary>Time limit for one check in minutes.</summary>
        public int CheckTimeoutMinutes { get; set; } = 5;

        /// <summary>Maximum number of pages per run.</summary>
        public int MaxPagesPerRun { get; set; } = 10000;

        /// <summary>Distinct internal links per page.</summary>
        public int MaxLinksPerPage { get; set; } = 500;

        /// <summary>Distinct internal image addresses per page.</summary>
        public int MaxImagesPerPage { get; set; } = 200;

        /// <summary>Unique link and image probe targets per run, including redirect destinations.</summary>
        public int MaxLinkTargetsPerRun { get; set; } = 50000;

        /// <summary>Redirects followed per link or image probe.</summary>
        public int MaxLinkRedirects { get; set; } = 10;
    }

    /// <summary>Rules for selecting content.</summary>
    public sealed class ScopeOptions
    {
        /// <summary>Paths excluded from audits.</summary>
        public string[] ExcludePaths { get; set; } = ["/umbraco", "/api", "/health"];

        /// <summary>Document types excluded from audits.</summary>
        public string[] ExcludeDocumentTypes { get; set; } = [];

        /// <summary>Whether to include unpublished drafts.</summary>
        public bool IncludeDrafts { get; set; } = false;
    }

    /// <summary>Audit data retention periods.</summary>
    public sealed class StorageOptions
    {
        /// <summary>Number of months to retain audit data.</summary>
        public int RetentionMonths { get; set; } = 12;

        /// <summary>Number of days a fix can be rolled back.</summary>
        public int FixRollbackDays { get; set; } = 30;
    }

    /// <summary>External services available to checks.</summary>
    public sealed class IntegrationsOptions
    {
        /// <summary>Google Search Console settings.</summary>
        public GoogleSearchConsoleOptions GoogleSearchConsole { get; set; } = new();

        /// <summary>PageSpeed Insights settings.</summary>
        public PageSpeedInsightsOptions PageSpeedInsights { get; set; } = new();

        /// <summary>Google Business Profile settings.</summary>
        public GoogleBusinessProfileOptions GoogleBusinessProfile { get; set; } = new();

        /// <summary>AI visibility settings.</summary>
        public AiVisibilityOptions AiVisibility { get; set; } = new();
    }

    /// <summary>Google Search Console connection settings.</summary>
    public sealed class GoogleSearchConsoleOptions
    {
        /// <summary>Whether to use Google Search Console.</summary>
        public bool Enabled { get; set; } = false;

        /// <summary>OAuth client identifier.</summary>
        public string ClientId { get; set; } = "";

        /// <summary>OAuth client secret.</summary>
        public string ClientSecret { get; set; } = "";
    }

    /// <summary>PageSpeed Insights request and cache limits.</summary>
    public sealed class PageSpeedInsightsOptions
    {
        /// <summary>Whether to use PageSpeed Insights.</summary>
        public bool Enabled { get; set; } = false;

        /// <summary>API key for PageSpeed Insights.</summary>
        public string ApiKey { get; set; } = "";

        /// <summary>Maximum number of pages to submit per run.</summary>
        public int MaxPagesPerRun { get; set; } = 50;

        /// <summary>Number of hours to cache results.</summary>
        public int CacheHours { get; set; } = 24;
    }

    /// <summary>Google Business Profile integration settings.</summary>
    public sealed class GoogleBusinessProfileOptions
    {
        /// <summary>Whether to use Google Business Profile.</summary>
        public bool Enabled { get; set; } = false;
    }

    /// <summary>AI visibility query settings.</summary>
    public sealed class AiVisibilityOptions
    {
        /// <summary>API key for OpenAI visibility queries.</summary>
        public string OpenAiApiKey { get; set; } = "";

        /// <summary>API key for Perplexity visibility queries.</summary>
        public string PerplexityApiKey { get; set; } = "";

        /// <summary>Whether to run AI visibility queries.</summary>
        public bool Enabled { get; set; } = false;

        /// <summary>Providers to query.</summary>
        public string[] Providers { get; set; } = [];

        /// <summary>Queries to submit.</summary>
        public string[] Queries { get; set; } = [];

        /// <summary>Monthly spending limit in US dollars.</summary>
        public decimal MonthlyBudgetUsd { get; set; } = 0;
    }

    /// <summary>Default limits used by page checks.</summary>
    public sealed class ThresholdsOptions
    {
        /// <summary>Minimum title length in characters.</summary>
        public int TitleLengthMin { get; set; } = 50;

        /// <summary>Maximum title length in characters.</summary>
        public int TitleLengthMax { get; set; } = 60;

        /// <summary>Minimum description length in characters.</summary>
        public int DescriptionLengthMin { get; set; } = 120;

        /// <summary>Maximum description length in characters.</summary>
        public int DescriptionLengthMax { get; set; } = 160;

        /// <summary>Minimum word count.</summary>
        public int MinContentWords { get; set; } = 300;

        /// <summary>Minimum number of internal links.</summary>
        public int MinInternalLinks { get; set; } = 3;

        /// <summary>Maximum image size in kilobytes.</summary>
        public int MaxImageSizeKb { get; set; } = 200;

        /// <summary>Maximum number of DOM nodes.</summary>
        public int MaxDomSize { get; set; } = 1500;
    }
}
