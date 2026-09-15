using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;

namespace Tedd.TUI.Archive;

/// <summary>
/// The value store of <see cref="DependencyObject"/> as it was before its lookup was optimized.
/// Every level of an inherited lookup probed both trigger tables, read
/// <see cref="ThemeManager.Current"/> (an <c>AsyncLocal</c>), asked the theme for a style value
/// through a lookup that allocated a delegate per call (<see cref="TuiThemeLegacy"/>), and then
/// recursed into the parent.
/// </summary>
/// <remarks>
/// Kept as close to the original as compiles outside the Tedd.TUI assembly, with three hooks:
/// <see cref="InheritanceParent"/> stands in for the live one; <see cref="StyleLookupType"/> is the
/// type style lookups use (the original used <c>GetType()</c>), so a parity test can pair a legacy
/// node with the live type it mirrors; and the theme lookup is the archived
/// <see cref="TuiThemeLegacy"/>. Trigger values are set through public methods here because the
/// live ones are internal.
/// </remarks>
public class DependencyObjectLegacy : INotifyPropertyChanged
{
    private readonly Dictionary<DependencyProperty, object> _localValues = new();
    private readonly Dictionary<DependencyProperty, object> _triggerValues = new();
    // Tracks properties for which SetValue was called while a trigger was active.
    // GetValue returns the local value for these, giving it precedence over the trigger.
    // Clearing the local value (ClearValue) removes the property from this set so that
    // the still-active trigger value is re-exposed instead of falling back to inherited/default.
    private readonly HashSet<DependencyProperty> _localOverridesActiveTrigger = new();

    protected virtual DependencyObjectLegacy? InheritanceParent => null;

    /// <summary>The element type used for theme style lookups; the original used <c>GetType()</c>.</summary>
    protected virtual Type StyleLookupType => GetType();

    public event PropertyChangedEventHandler? PropertyChanged;

    public object? GetValue(DependencyProperty dp)
    {
        // A local value explicitly set while a trigger is active takes highest precedence.
        if (_localOverridesActiveTrigger.Contains(dp) && _localValues.TryGetValue(dp, out var overrideValue))
        {
            return overrideValue;
        }
        // Active trigger values take precedence over pre-existing local values.
        if (_triggerValues.TryGetValue(dp, out var triggerValue))
        {
            return triggerValue;
        }
        if (_localValues.TryGetValue(dp, out var localValue))
        {
            return localValue;
        }
        // Theme style values rank below local/trigger values but above inheritance and
        // registration defaults, matching WPF's precedence for theme styles. Inherited
        // properties still resolve theme styles of ancestors naturally because the
        // parent walk re-enters GetValue on each ancestor.
        if (TuiThemeLegacy.For(ThemeManager.Current).TryGetStyleValue(StyleLookupType, dp, out var themeValue))
        {
            return themeValue;
        }
        if (dp.IsInherited && InheritanceParent != null)
        {
            return InheritanceParent.GetValue(dp);
        }
        return dp.DefaultValue;
    }

    public void SetValue(DependencyProperty dp, object? value)
    {
        value = DependencyObject.CoerceLegacyColor(dp, value);

        ValidateValue(dp, value);

        object? oldEffective = GetValue(dp);

        _localValues[dp] = value ?? null!;

        if (_triggerValues.ContainsKey(dp))
        {
            _localOverridesActiveTrigger.Add(dp);
        }

        if (!Equals(oldEffective, GetValue(dp)))
        {
            OnPropertyChanged(dp);
        }
    }

    private static void ValidateValue(DependencyProperty dp, object? value)
    {
        if (value == null)
        {
            if (dp.PropertyType.IsValueType && Nullable.GetUnderlyingType(dp.PropertyType) == null)
            {
                throw new ArgumentException($"Null is not assignable to property {dp.Name} of non-nullable type {dp.PropertyType}");
            }
            return;
        }

        if (!dp.PropertyType.IsInstanceOfType(value))
        {
            throw new ArgumentException($"Value of type {value.GetType()} is not assignable to property {dp.Name} of type {dp.PropertyType}");
        }
    }

    public void ClearValue(DependencyProperty dp)
    {
        object? oldEffective = GetValue(dp);

        bool removedLocal = _localValues.Remove(dp);
        bool removedOverride = _localOverridesActiveTrigger.Remove(dp);
        if (!removedLocal && !removedOverride) return;

        if (!Equals(oldEffective, GetValue(dp)))
        {
            OnPropertyChanged(dp);
        }
    }

    public bool HasLocalValue(DependencyProperty dp)
    {
        return _localValues.ContainsKey(dp);
    }

    public void SetTriggerValue(DependencyProperty dp, object? value)
    {
        value = DependencyObject.CoerceLegacyColor(dp, value);

        ValidateValue(dp, value);

        object? oldEffective = GetValue(dp);
        _triggerValues[dp] = value ?? null!;

        if (!Equals(oldEffective, GetValue(dp)))
        {
            OnPropertyChanged(dp);
        }
    }

    public void ClearTriggerValue(DependencyProperty dp)
    {
        object? oldEffective = GetValue(dp);
        if (_triggerValues.Remove(dp))
        {
            _localOverridesActiveTrigger.Remove(dp);

            if (!Equals(oldEffective, GetValue(dp)))
            {
                OnPropertyChanged(dp);
            }
        }
    }

    protected virtual void OnPropertyChanged(DependencyProperty dp)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(dp.Name));
    }
}

/// <summary>
/// The style lookup of <see cref="TuiTheme"/> as it was before it was optimized: every call went
/// through <c>ConcurrentDictionary.GetOrAdd</c> with the <c>BuildMergedStyle</c> method group, which
/// allocates a new delegate each time.
/// </summary>
/// <remarks>
/// The original was an instance method of the theme with a cache per theme. The archive wraps a
/// live <see cref="TuiTheme"/>, keeps that cache here, and remembers the last theme it wrapped, so a
/// lookup against the same theme costs one reference compare on top of the original. The cache has
/// no invalidation hook: do not change the styles of a theme after it was used through this class.
/// </remarks>
public sealed class TuiThemeLegacy
{
    private static TuiThemeLegacy? _last;

    private readonly ConcurrentDictionary<Type, Dictionary<DependencyProperty, object?>?> _mergedStyleCache = new();

    private TuiThemeLegacy(TuiTheme theme) => Theme = theme;

    /// <summary>The live theme whose styles this lookup reads.</summary>
    public TuiTheme Theme { get; }

    /// <summary>The archived lookup for <paramref name="theme"/>.</summary>
    public static TuiThemeLegacy For(TuiTheme theme)
    {
        var last = _last;
        if (last != null && ReferenceEquals(last.Theme, theme))
            return last;

        last = new TuiThemeLegacy(theme);
        _last = last;
        return last;
    }

    public bool TryGetStyleValue(Type type, DependencyProperty dp, out object? value)
    {
        var merged = _mergedStyleCache.GetOrAdd(type, BuildMergedStyle);
        if (merged != null && merged.TryGetValue(dp, out value))
            return true;

        value = null;
        return false;
    }

    private Dictionary<DependencyProperty, object?>? BuildMergedStyle(Type type)
    {
        var styles = Theme.Styles;
        List<(Style Style, int Depth, int Index)>? matches = null;
        for (int i = 0; i < styles.Count; i++)
        {
            var style = styles[i];
            if (style.TargetType != null && style.TargetType.IsAssignableFrom(type))
                (matches ??= new()).Add((style, TypeDepth(style.TargetType), i));
        }

        if (matches == null) return null;

        // Base-type styles first so more derived target types override shared
        // properties; declaration order breaks ties (later styles win).
        matches.Sort((a, b) =>
        {
            int cmp = a.Depth.CompareTo(b.Depth);
            return cmp != 0 ? cmp : a.Index.CompareTo(b.Index);
        });

        var merged = new Dictionary<DependencyProperty, object?>();
        foreach (var (style, _, _) in matches)
        {
            foreach (var setter in style.Setters)
            {
                if (setter.Property == null) continue;
                merged[setter.Property] = DependencyObject.CoerceLegacyColor(setter.Property, setter.Value);
            }
        }

        return merged.Count > 0 ? merged : null;
    }

    private static int TypeDepth(Type type)
    {
        int depth = 0;
        for (var t = type; t != null; t = t.BaseType) depth++;
        return depth;
    }
}
